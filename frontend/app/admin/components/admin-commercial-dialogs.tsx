import React, { useEffect, useMemo, useRef, useState } from "react";
import { useTranslation } from "react-i18next";
import {
  Alert,
  Button,
  Dialog,
  SearchField,
  Select,
  TextField
} from "../../../components/primitives/index.ts";
import { useAdminOutletContext } from "../shell/admin-shell.tsx";
import {
  useAmendSubscriptionMutation,
  useControlPlanePlans,
  useControlPlaneTrialSettings,
  useConvertTrialMutation,
  useIssueSubscriptionMutation,
  useIssueTrialMutation,
  useRenewSubscriptionMutation
} from "../hooks/use-control-plane-queries.ts";
import {
  extractControlPlaneErrorCode,
  getControlPlaneErrorMessageKey,
  type ControlPlanePeriodUnit,
  type ControlPlanePlan,
  type ControlPlaneSubscription,
  type ControlPlaneTrial
} from "../services/control-plane-api.ts";
import { AdminMfaStepUpDialog } from "./admin-mfa-step-up-dialog.tsx";

function toDateInputValue(isoOrDate: Date | string): string {
  const d = typeof isoOrDate === "string" ? new Date(isoOrDate) : isoOrDate;
  return Number.isNaN(d.getTime()) ? new Date().toISOString().slice(0, 10) : d.toISOString().slice(0, 10);
}

function addDaysIso(startDateStr: string, days: number): string {
  const base = new Date(`${startDateStr}T00:00:00.000Z`);
  base.setUTCDate(base.getUTCDate() + days);
  return base.toISOString().slice(0, 10);
}

function addPeriodIso(startDateStr: string, unit: ControlPlanePeriodUnit, count: number): string {
  const base = new Date(`${startDateStr}T00:00:00.000Z`);
  if (unit === "Day") base.setUTCDate(base.getUTCDate() + count);
  else if (unit === "Year") base.setUTCFullYear(base.getUTCFullYear() + count);
  else base.setUTCMonth(base.getUTCMonth() + count);
  return base.toISOString().slice(0, 10);
}

function usePublishedPlansOptions(plans: readonly ControlPlanePlan[] | undefined, lang: string) {
  return useMemo(() => {
    const published = (plans ?? []).filter(
      (p) => p.active && p.publishedVersion && p.publishedVersion >= 1
    );
    const isArabic = lang.startsWith("ar");
    return {
      published,
      options: published.map((p) => ({
        id: p.id,
        label: `${isArabic ? p.nameAr || p.name : p.name} (#${p.publishedVersion})`
      }))
    };
  }, [lang, plans]);
}

export function IssueTrialDialog({
  isOpen,
  onClose,
  customerId,
  tenantId: initialTenantId,
  onSuccess
}: {
  readonly isOpen: boolean;
  readonly onClose: () => void;
  readonly customerId: string;
  readonly tenantId?: string | undefined;
  readonly onSuccess?: () => void;
}): React.JSX.Element {
  const { t, i18n } = useTranslation(["controlPlane", "common"]);
  const { operatorId, permissionFingerprint } = useAdminOutletContext();
  const [planSearch, setPlanSearch] = useState("");
  const plansQuery = useControlPlanePlans(
    operatorId,
    permissionFingerprint,
    { active: true, publishedOnly: true, search: planSearch, pageSize: 25 },
    isOpen
  );
  const trialSettingsQuery = useControlPlaneTrialSettings(operatorId, permissionFingerprint, isOpen);
  const issueMutation = useIssueTrialMutation(operatorId, permissionFingerprint);

  const { published, options: planOptions } = usePublishedPlansOptions(plansQuery.data, i18n.language);

  const [tenantId, setTenantId] = useState(initialTenantId ?? "");
  const [planId, setPlanId] = useState("");
  const [startsAt, setStartsAt] = useState(() => toDateInputValue(new Date()));
  const [expiresAt, setExpiresAt] = useState("");
  const [overrideUsers, setOverrideUsers] = useState("");
  const [error, setError] = useState<string | null>(null);
  const idempotencyKeyRef = useRef(`trial-${customerId.slice(0, 8)}-${Date.now()}`);

  useEffect(() => {
    if (initialTenantId) setTenantId(initialTenantId);
  }, [initialTenantId]);

  useEffect(() => {
    if (!planId && published[0]) {
      setPlanId(published[0].id);
    }
  }, [planId, published]);

  useEffect(() => {
    if (trialSettingsQuery.data?.defaultDurationDays && !expiresAt) {
      setExpiresAt(addDaysIso(startsAt, trialSettingsQuery.data.defaultDurationDays));
    }
  }, [expiresAt, startsAt, trialSettingsQuery.data]);

  const selectedPlan = published.find((p) => p.id === planId);

  const handleSubmit = async (e: React.FormEvent) => {
    e.preventDefault();
    if (!selectedPlan || !selectedPlan.publishedVersion) return;
    setError(null);
    const overrideGrants =
      overrideUsers.trim() !== ""
        ? [{ type: "Limit", key: "users", limit: Math.max(0, Number(overrideUsers) || 0) }]
        : null;
    try {
      await issueMutation.mutateAsync({
        customerId,
        tenantId: tenantId.trim(),
        planId: selectedPlan.id,
        planVersion: selectedPlan.publishedVersion,
        startsAt: new Date(`${startsAt}T00:00:00.000Z`).toISOString(),
        expiresAt: new Date(`${expiresAt}T23:59:59.000Z`).toISOString(),
        overrideGrants,
        idempotencyKey: idempotencyKeyRef.current
      });
      idempotencyKeyRef.current = `trial-${customerId.slice(0, 8)}-${Date.now()}`;
      onSuccess?.();
      onClose();
    } catch (err) {
      setError(t(getControlPlaneErrorMessageKey(err)));
    }
  };

  return (
    <Dialog isOpen={isOpen} onOpenChange={(o) => !o && onClose()} title={t("controlPlane:trials.issueTrial")} size="medium">
      <form onSubmit={(e) => void handleSubmit(e)} style={{ display: "flex", flexDirection: "column", gap: "1rem" }}>
        {error ? <Alert variant="danger" title={t("common:states.error")}>{error}</Alert> : null}
        {trialSettingsQuery.isSuccess && trialSettingsQuery.data === null ? (
          <Alert variant="info" title={t("controlPlane:trials.settingsTitle")}>
            {t("controlPlane:trials.defaultDaysNotSet")}
          </Alert>
        ) : null}

        {!initialTenantId ? (
          <Alert variant="warning" title={t("controlPlane:provisioning.title")}>
            {t("controlPlane:provisioning.trialWorkspaceRequired")}
          </Alert>
        ) : null}

        <SearchField
          placeholder={t("controlPlane:plans.searchPlaceholder")}
          ariaLabel={t("controlPlane:plans.searchPlaceholder")}
          onSearch={setPlanSearch}
          isPending={plansQuery.isFetching}
        />
        <Select
          label={t("controlPlane:trials.form.plan")}
          selectedKey={planId}
          onSelectionChange={(key) => setPlanId(String(key))}
          options={planOptions}
        />

        <div style={{ display: "grid", gridTemplateColumns: "1fr 1fr", gap: "0.75rem" }}>
          <TextField
            id="cp-trial-start"
            label={t("controlPlane:trials.form.startsAt")}
            type="date"
            value={startsAt}
            onChange={(val) => {
              setStartsAt(val);
              if (trialSettingsQuery.data?.defaultDurationDays) {
                setExpiresAt(addDaysIso(val, trialSettingsQuery.data.defaultDurationDays));
              }
            }}
            isRequired
          />
          <TextField
            id="cp-trial-end"
            label={t("controlPlane:trials.form.expiresAt")}
            type="date"
            value={expiresAt}
            onChange={setExpiresAt}
            isRequired
          />
        </div>

        <TextField
          id="cp-trial-users-override"
          label={t("controlPlane:trials.form.overrideUsersLimit")}
          value={overrideUsers}
          onChange={setOverrideUsers}
          inputMode="numeric"
        />

        <div style={{ display: "flex", justifyContent: "flex-end", gap: "0.5rem" }}>
          <Button type="button" variant="secondary" onClick={onClose}>
            {t("common:actions.cancel")}
          </Button>
          <Button
            type="submit"
            variant="primary"
            isLoading={issueMutation.isPending}
            isDisabled={!selectedPlan || !tenantId.trim() || !expiresAt}
            data-testid="submit-issue-trial-btn"
          >
            {t("controlPlane:trials.form.submitIssue")}
          </Button>
        </div>
      </form>
    </Dialog>
  );
}

export function IssueSubscriptionDialog({
  isOpen,
  onClose,
  customerId,
  tenantId: initialTenantId,
  onSuccess
}: {
  readonly isOpen: boolean;
  readonly onClose: () => void;
  readonly customerId: string;
  readonly tenantId?: string | undefined;
  readonly onSuccess?: () => void;
}): React.JSX.Element {
  const { t, i18n } = useTranslation(["controlPlane", "common"]);
  const { operatorId, permissionFingerprint } = useAdminOutletContext();
  const [planSearch, setPlanSearch] = useState("");
  const plansQuery = useControlPlanePlans(
    operatorId,
    permissionFingerprint,
    { active: true, publishedOnly: true, search: planSearch, pageSize: 25 },
    isOpen
  );
  const issueMutation = useIssueSubscriptionMutation(operatorId, permissionFingerprint);
  const { published, options: planOptions } = usePublishedPlansOptions(plansQuery.data, i18n.language);

  const [tenantId, setTenantId] = useState(initialTenantId ?? "");
  const [planId, setPlanId] = useState("");
  const [startsAt, setStartsAt] = useState(() => toDateInputValue(new Date()));
  const [validUntil, setValidUntil] = useState(() => addPeriodIso(toDateInputValue(new Date()), "Month", 1));
  const [agreedAmount, setAgreedAmount] = useState("0");
  const [currencyCode, setCurrencyCode] = useState("EGP");
  const [periodUnit, setPeriodUnit] = useState<ControlPlanePeriodUnit>("Month");
  const [periodCount, setPeriodCount] = useState("1");
  const [error, setError] = useState<string | null>(null);
  const idempotencyKeyRef = useRef(`sub-${customerId.slice(0, 8)}-${Date.now()}`);

  useEffect(() => {
    if (initialTenantId) setTenantId(initialTenantId);
  }, [initialTenantId]);

  useEffect(() => {
    if (!planId && published[0]) {
      const first = published[0];
      setPlanId(first.id);
      setAgreedAmount(String(first.price ?? 0));
      setCurrencyCode(first.currencyCode ?? "EGP");
      const unit: ControlPlanePeriodUnit =
        first.periodUnit === "Day" || first.periodUnit === "Year" ? first.periodUnit : "Month";
      const count = first.periodCount ?? 1;
      setPeriodUnit(unit);
      setPeriodCount(String(count));
      setValidUntil(addPeriodIso(startsAt, unit, count));
    }
  }, [planId, published, startsAt]);

  const selectedPlan = published.find((p) => p.id === planId);

  const handlePlanChange = (nextPlanId: string) => {
    setPlanId(nextPlanId);
    const p = published.find((item) => item.id === nextPlanId);
    if (p) {
      setAgreedAmount(String(p.price ?? 0));
      setCurrencyCode(p.currencyCode ?? "EGP");
      const unit: ControlPlanePeriodUnit =
        p.periodUnit === "Day" || p.periodUnit === "Year" ? p.periodUnit : "Month";
      const count = p.periodCount ?? 1;
      setPeriodUnit(unit);
      setPeriodCount(String(count));
      setValidUntil(addPeriodIso(startsAt, unit, count));
    }
  };

  const handleSubmit = async (e: React.FormEvent) => {
    e.preventDefault();
    if (!selectedPlan || !selectedPlan.publishedVersion) return;
    setError(null);
    try {
      await issueMutation.mutateAsync({
        customerId,
        tenantId: tenantId.trim(),
        planId: selectedPlan.id,
        planVersion: selectedPlan.publishedVersion,
        startsAt: new Date(`${startsAt}T00:00:00.000Z`).toISOString(),
        validUntil: new Date(`${validUntil}T23:59:59.000Z`).toISOString(),
        agreedAmount: Number(agreedAmount) || 0,
        currencyCode: currencyCode.trim().toUpperCase(),
        periodUnit,
        periodCount: Math.max(1, Number(periodCount) || 1),
        idempotencyKey: idempotencyKeyRef.current
      });
      idempotencyKeyRef.current = `sub-${customerId.slice(0, 8)}-${Date.now()}`;
      onSuccess?.();
      onClose();
    } catch (err) {
      setError(t(getControlPlaneErrorMessageKey(err)));
    }
  };

  return (
    <Dialog isOpen={isOpen} onOpenChange={(o) => !o && onClose()} title={t("controlPlane:subscriptions.issueSubscription")} size="medium">
      <form onSubmit={(e) => void handleSubmit(e)} style={{ display: "flex", flexDirection: "column", gap: "1rem" }}>
        {error ? <Alert variant="danger" title={t("common:states.error")}>{error}</Alert> : null}

        {!initialTenantId ? (
          <Alert variant="warning" title={t("controlPlane:provisioning.title")}>
            {t("controlPlane:provisioning.subscriptionWorkspaceRequired")}
          </Alert>
        ) : null}

        <SearchField
          placeholder={t("controlPlane:plans.searchPlaceholder")}
          ariaLabel={t("controlPlane:plans.searchPlaceholder")}
          onSearch={setPlanSearch}
          isPending={plansQuery.isFetching}
        />
        <Select
          label={t("controlPlane:subscriptions.form.plan")}
          selectedKey={planId}
          onSelectionChange={(key) => handlePlanChange(String(key))}
          options={planOptions}
        />

        <div style={{ display: "grid", gridTemplateColumns: "1fr 1fr", gap: "0.75rem" }}>
          <TextField
            id="cp-sub-amount"
            label={t("controlPlane:subscriptions.form.agreedAmount")}
            value={agreedAmount}
            onChange={setAgreedAmount}
            inputMode="decimal"
            isRequired
          />
          <TextField
            id="cp-sub-currency"
            label={t("controlPlane:subscriptions.form.currencyCode")}
            value={currencyCode}
            onChange={(val) => setCurrencyCode(val.toUpperCase())}
            isRequired
          />
          <Select
            label={t("controlPlane:subscriptions.form.periodUnit")}
            selectedKey={periodUnit}
            onSelectionChange={(key) =>
              setPeriodUnit(key === "Day" || key === "Year" ? key : "Month")
            }
            options={[
              { id: "Day", label: t("controlPlane:plans.periodUnit.Day") },
              { id: "Month", label: t("controlPlane:plans.periodUnit.Month") },
              { id: "Year", label: t("controlPlane:plans.periodUnit.Year") }
            ]}
          />
          <TextField
            id="cp-sub-period-count"
            label={t("controlPlane:subscriptions.form.periodCount")}
            value={periodCount}
            onChange={setPeriodCount}
            inputMode="numeric"
            isRequired
          />
          <TextField
            id="cp-sub-start"
            label={t("controlPlane:subscriptions.form.startsAt")}
            type="date"
            value={startsAt}
            onChange={setStartsAt}
            isRequired
          />
          <TextField
            id="cp-sub-end"
            label={t("controlPlane:subscriptions.form.validUntil")}
            type="date"
            value={validUntil}
            onChange={setValidUntil}
            isRequired
          />
        </div>

        <div style={{ display: "flex", justifyContent: "flex-end", gap: "0.5rem" }}>
          <Button type="button" variant="secondary" onClick={onClose}>
            {t("common:actions.cancel")}
          </Button>
          <Button
            type="submit"
            variant="primary"
            isLoading={issueMutation.isPending}
            isDisabled={!selectedPlan || !tenantId.trim()}
            data-testid="submit-issue-subscription-btn"
          >
            {t("controlPlane:subscriptions.form.submitIssue")}
          </Button>
        </div>
      </form>
    </Dialog>
  );
}

export function ConvertTrialDialog({
  trial,
  onClose,
  onSuccess
}: {
  readonly trial: ControlPlaneTrial | null;
  readonly onClose: () => void;
  readonly onSuccess?: () => void;
}): React.JSX.Element {
  const { t, i18n } = useTranslation(["controlPlane", "common"]);
  const { operatorId, permissionFingerprint } = useAdminOutletContext();
  const [planSearch, setPlanSearch] = useState("");
  const plansQuery = useControlPlanePlans(
    operatorId,
    permissionFingerprint,
    { active: true, publishedOnly: true, search: planSearch, pageSize: 25 },
    Boolean(trial)
  );
  const convertMutation = useConvertTrialMutation(operatorId, permissionFingerprint);
  const { published, options: planOptions } = usePublishedPlansOptions(plansQuery.data, i18n.language);

  const [planId, setPlanId] = useState("");
  const [startsAt, setStartsAt] = useState(() => toDateInputValue(new Date()));
  const [validUntil, setValidUntil] = useState(() => addPeriodIso(toDateInputValue(new Date()), "Month", 1));
  const [agreedAmount, setAgreedAmount] = useState("0");
  const [currencyCode, setCurrencyCode] = useState("EGP");
  const [periodUnit, setPeriodUnit] = useState<ControlPlanePeriodUnit>("Month");
  const [periodCount, setPeriodCount] = useState("1");
  const [error, setError] = useState<string | null>(null);
  const idempotencyKeyRef = useRef(`conv-${Date.now()}`);

  useEffect(() => {
    if (!trial || published.length === 0) return;
    const match = published.find((p) => p.id === trial.planId) ?? published[0];
    if (!match) return;
    setPlanId(match.id);
    setAgreedAmount(String(match.price ?? 0));
    setCurrencyCode(match.currencyCode ?? "EGP");
    const unit: ControlPlanePeriodUnit =
      match.periodUnit === "Day" || match.periodUnit === "Year" ? match.periodUnit : "Month";
    const count = match.periodCount ?? 1;
    setPeriodUnit(unit);
    setPeriodCount(String(count));
    const today = toDateInputValue(new Date());
    setStartsAt(today);
    setValidUntil(addPeriodIso(today, unit, count));
    idempotencyKeyRef.current = `conv-${trial.id.slice(0, 8)}-${Date.now()}`;
    setError(null);
  }, [published, trial]);

  const selectedPlan = published.find((p) => p.id === planId);

  const handleSubmit = async (e: React.FormEvent) => {
    e.preventDefault();
    if (!trial || !selectedPlan || !selectedPlan.publishedVersion) return;
    setError(null);
    try {
      await convertMutation.mutateAsync({
        trialId: trial.id,
        request: {
          expectedVersion: trial.version,
          subscription: {
            customerId: trial.customerId,
            tenantId: trial.tenantId,
            planId: selectedPlan.id,
            planVersion: selectedPlan.publishedVersion,
            startsAt: new Date(`${startsAt}T00:00:00.000Z`).toISOString(),
            validUntil: new Date(`${validUntil}T23:59:59.000Z`).toISOString(),
            agreedAmount: Number(agreedAmount) || 0,
            currencyCode: currencyCode.trim().toUpperCase(),
            periodUnit,
            periodCount: Math.max(1, Number(periodCount) || 1),
            idempotencyKey: idempotencyKeyRef.current
          }
        }
      });
      onSuccess?.();
      onClose();
    } catch (err) {
      setError(t(getControlPlaneErrorMessageKey(err)));
    }
  };

  return (
    <Dialog isOpen={Boolean(trial)} onOpenChange={(o) => !o && onClose()} title={t("controlPlane:trials.convertModal.title")} size="medium">
      <form onSubmit={(e) => void handleSubmit(e)} style={{ display: "flex", flexDirection: "column", gap: "1rem" }}>
        {error ? <Alert variant="danger" title={t("common:states.error")}>{error}</Alert> : null}

        <SearchField
          placeholder={t("controlPlane:plans.searchPlaceholder")}
          ariaLabel={t("controlPlane:plans.searchPlaceholder")}
          onSearch={setPlanSearch}
          isPending={plansQuery.isFetching}
        />
        <Select
          label={t("controlPlane:trials.form.plan")}
          selectedKey={planId}
          onSelectionChange={(key) => {
            const p = published.find((item) => item.id === String(key));
            setPlanId(String(key));
            if (p) {
              setAgreedAmount(String(p.price ?? 0));
              setCurrencyCode(p.currencyCode ?? "EGP");
            }
          }}
          options={planOptions}
        />

        <div style={{ display: "grid", gridTemplateColumns: "1fr 1fr", gap: "0.75rem" }}>
          <TextField
            id="cp-conv-amount"
            label={t("controlPlane:trials.convertModal.agreedAmount")}
            value={agreedAmount}
            onChange={setAgreedAmount}
            inputMode="decimal"
            isRequired
          />
          <TextField
            id="cp-conv-currency"
            label={t("controlPlane:trials.convertModal.currencyCode")}
            value={currencyCode}
            onChange={(val) => setCurrencyCode(val.toUpperCase())}
            isRequired
          />
          <Select
            label={t("controlPlane:trials.convertModal.periodUnit")}
            selectedKey={periodUnit}
            onSelectionChange={(key) =>
              setPeriodUnit(key === "Day" || key === "Year" ? key : "Month")
            }
            options={[
              { id: "Day", label: t("controlPlane:plans.periodUnit.Day") },
              { id: "Month", label: t("controlPlane:plans.periodUnit.Month") },
              { id: "Year", label: t("controlPlane:plans.periodUnit.Year") }
            ]}
          />
          <TextField
            id="cp-conv-period-count"
            label={t("controlPlane:trials.convertModal.periodCount")}
            value={periodCount}
            onChange={setPeriodCount}
            inputMode="numeric"
            isRequired
          />
          <TextField
            id="cp-conv-start"
            label={t("controlPlane:trials.convertModal.startsAt")}
            type="date"
            value={startsAt}
            onChange={setStartsAt}
            isRequired
          />
          <TextField
            id="cp-conv-end"
            label={t("controlPlane:trials.convertModal.validUntil")}
            type="date"
            value={validUntil}
            onChange={setValidUntil}
            isRequired
          />
        </div>

        <div style={{ display: "flex", justifyContent: "flex-end", gap: "0.5rem" }}>
          <Button type="button" variant="secondary" onClick={onClose}>
            {t("common:actions.cancel")}
          </Button>
          <Button type="submit" variant="primary" isLoading={convertMutation.isPending} data-testid="submit-convert-trial-btn">
            {t("controlPlane:trials.convertModal.submit")}
          </Button>
        </div>
      </form>
    </Dialog>
  );
}

export function RenewSubscriptionDialog({
  subscription,
  onClose,
  onSuccess
}: {
  readonly subscription: ControlPlaneSubscription | null;
  readonly onClose: () => void;
  readonly onSuccess?: () => void;
}): React.JSX.Element {
  const { t } = useTranslation(["controlPlane", "common"]);
  const { operatorId, permissionFingerprint } = useAdminOutletContext();
  const renewMutation = useRenewSubscriptionMutation(operatorId, permissionFingerprint);

  const [startsAt, setStartsAt] = useState("");
  const [validUntil, setValidUntil] = useState("");
  const [agreedAmount, setAgreedAmount] = useState("");
  const [currencyCode, setCurrencyCode] = useState("EGP");
  const [periodUnit, setPeriodUnit] = useState<ControlPlanePeriodUnit>("Month");
  const [periodCount, setPeriodCount] = useState("1");
  const [reason, setReason] = useState("");
  const [error, setError] = useState<string | null>(null);
  const [mfaPending, setMfaPending] = useState<(() => Promise<void>) | null>(null);
  const idempotencyKeyRef = useRef(`ren-${Date.now()}`);

  useEffect(() => {
    if (!subscription) return;
    const minStart = addDaysIso(toDateInputValue(subscription.validUntil), 1);
    setStartsAt(minStart);
    setValidUntil(addPeriodIso(minStart, "Month", 1));
    setAgreedAmount(String(subscription.agreedAmount));
    setCurrencyCode(subscription.currencyCode);
    setPeriodUnit("Month");
    setPeriodCount("1");
    setReason("");
    setError(null);
    idempotencyKeyRef.current = `ren-${subscription.id.slice(0, 8)}-${Date.now()}`;
  }, [subscription]);

  const submitRenewal = async () => {
    if (!subscription) return;
    setError(null);
    try {
      await renewMutation.mutateAsync({
        subscriptionId: subscription.id,
        request: {
          expectedVersion: subscription.version,
          startsAt: new Date(`${startsAt}T00:00:00.000Z`).toISOString(),
          validUntil: new Date(`${validUntil}T23:59:59.000Z`).toISOString(),
          agreedAmount: Number(agreedAmount) || 0,
          currencyCode: currencyCode.trim().toUpperCase(),
          periodUnit,
          periodCount: Math.max(1, Number(periodCount) || 1),
          idempotencyKey: idempotencyKeyRef.current,
          reason: reason.trim()
        }
      });
      onSuccess?.();
      onClose();
    } catch (err) {
      if (extractControlPlaneErrorCode(err) === "auth.mfa_step_up_required") {
        setMfaPending(() => submitRenewal);
        return;
      }
      setError(t(getControlPlaneErrorMessageKey(err)));
    }
  };

  return (
    <>
      <Dialog isOpen={Boolean(subscription)} onOpenChange={(o) => !o && onClose()} title={t("controlPlane:subscriptions.renewModal.title")} size="medium">
        <form
          onSubmit={(e) => {
            e.preventDefault();
            void submitRenewal();
          }}
          style={{ display: "flex", flexDirection: "column", gap: "1rem" }}
        >
          <Alert variant="info" title={t("controlPlane:subscriptions.renewModal.title")}>
            {t("controlPlane:subscriptions.renewModal.hint")}
          </Alert>
          {error ? <Alert variant="danger" title={t("common:states.error")}>{error}</Alert> : null}

          <div style={{ display: "grid", gridTemplateColumns: "1fr 1fr", gap: "0.75rem" }}>
            <TextField
              id="cp-ren-start"
              label={t("controlPlane:subscriptions.renewModal.startsAt")}
              type="date"
              value={startsAt}
              onChange={setStartsAt}
              isRequired
            />
            <TextField
              id="cp-ren-end"
              label={t("controlPlane:subscriptions.renewModal.validUntil")}
              type="date"
              value={validUntil}
              onChange={setValidUntil}
              isRequired
            />
            <TextField
              id="cp-ren-amount"
              label={t("controlPlane:subscriptions.renewModal.agreedAmount")}
              value={agreedAmount}
              onChange={setAgreedAmount}
              inputMode="decimal"
              isRequired
            />
            <TextField
              id="cp-ren-currency"
              label={t("controlPlane:subscriptions.form.currencyCode")}
              value={currencyCode}
              onChange={(val) => setCurrencyCode(val.toUpperCase())}
              isRequired
            />
            <Select
              label={t("controlPlane:subscriptions.form.periodUnit")}
              selectedKey={periodUnit}
              onSelectionChange={(key) =>
                setPeriodUnit(key === "Day" || key === "Year" ? key : "Month")
              }
              options={[
                { id: "Day", label: t("controlPlane:plans.periodUnit.Day") },
                { id: "Month", label: t("controlPlane:plans.periodUnit.Month") },
                { id: "Year", label: t("controlPlane:plans.periodUnit.Year") }
              ]}
            />
            <TextField
              id="cp-ren-period-count"
              label={t("controlPlane:subscriptions.form.periodCount")}
              value={periodCount}
              onChange={setPeriodCount}
              inputMode="numeric"
              isRequired
            />
          </div>

          <TextField
            id="cp-ren-reason"
            label={t("controlPlane:subscriptions.renewModal.reason")}
            value={reason}
            onChange={setReason}
            isRequired
          />

          <div style={{ display: "flex", justifyContent: "flex-end", gap: "0.5rem" }}>
            <Button type="button" variant="secondary" onClick={onClose}>
              {t("common:actions.cancel")}
            </Button>
            <Button type="submit" variant="primary" isLoading={renewMutation.isPending} data-testid="submit-renew-subscription-btn">
              {t("controlPlane:subscriptions.renewModal.submit")}
            </Button>
          </div>
        </form>
      </Dialog>

      <AdminMfaStepUpDialog
        isOpen={Boolean(mfaPending)}
        onClose={() => setMfaPending(null)}
        onVerified={async () => {
          const fn = mfaPending;
          setMfaPending(null);
          if (fn) await fn();
        }}
      />
    </>
  );
}

export function AmendSubscriptionDialog({
  subscription,
  onClose,
  onSuccess
}: {
  readonly subscription: ControlPlaneSubscription | null;
  readonly onClose: () => void;
  readonly onSuccess?: () => void;
}): React.JSX.Element {
  const { t, i18n } = useTranslation(["controlPlane", "common"]);
  const { operatorId, permissionFingerprint } = useAdminOutletContext();
  const [planSearch, setPlanSearch] = useState("");
  const plansQuery = useControlPlanePlans(
    operatorId,
    permissionFingerprint,
    { active: true, publishedOnly: true, search: planSearch, pageSize: 25 },
    Boolean(subscription)
  );
  const amendMutation = useAmendSubscriptionMutation(operatorId, permissionFingerprint);
  const { published, options: planOptions } = usePublishedPlansOptions(plansQuery.data, i18n.language);

  const [planId, setPlanId] = useState("");
  const [agreedAmount, setAgreedAmount] = useState("");
  const [currencyCode, setCurrencyCode] = useState("EGP");
  const [periodUnit, setPeriodUnit] = useState<ControlPlanePeriodUnit>("Month");
  const [periodCount, setPeriodCount] = useState("1");
  const [reason, setReason] = useState("");
  const [error, setError] = useState<string | null>(null);
  const [mfaPending, setMfaPending] = useState<(() => Promise<void>) | null>(null);

  useEffect(() => {
    if (!subscription) return;
    setPlanId(subscription.planId);
    setAgreedAmount(String(subscription.agreedAmount));
    setCurrencyCode(subscription.currencyCode);
    setPeriodUnit("Month");
    setPeriodCount("1");
    setReason("");
    setError(null);
  }, [subscription]);

  const selectedPlan = published.find((p) => p.id === planId);

  const submitAmend = async () => {
    if (!subscription || !selectedPlan || !selectedPlan.publishedVersion) return;
    setError(null);
    try {
      await amendMutation.mutateAsync({
        subscriptionId: subscription.id,
        request: {
          expectedVersion: subscription.version,
          planId: selectedPlan.id,
          planVersion: selectedPlan.publishedVersion,
          agreedAmount: Number(agreedAmount) || 0,
          currencyCode: currencyCode.trim().toUpperCase(),
          periodUnit,
          periodCount: Math.max(1, Number(periodCount) || 1),
          reason: reason.trim()
        }
      });
      onSuccess?.();
      onClose();
    } catch (err) {
      if (extractControlPlaneErrorCode(err) === "auth.mfa_step_up_required") {
        setMfaPending(() => submitAmend);
        return;
      }
      setError(t(getControlPlaneErrorMessageKey(err)));
    }
  };

  return (
    <>
      <Dialog isOpen={Boolean(subscription)} onOpenChange={(o) => !o && onClose()} title={t("controlPlane:subscriptions.amendModal.title")} size="medium">
        <form
          onSubmit={(e) => {
            e.preventDefault();
            void submitAmend();
          }}
          style={{ display: "flex", flexDirection: "column", gap: "1rem" }}
        >
          {error ? <Alert variant="danger" title={t("common:states.error")}>{error}</Alert> : null}

          <SearchField
            placeholder={t("controlPlane:plans.searchPlaceholder")}
            ariaLabel={t("controlPlane:plans.searchPlaceholder")}
            onSearch={setPlanSearch}
            isPending={plansQuery.isFetching}
          />
          <Select
            label={t("controlPlane:subscriptions.amendModal.plan")}
            selectedKey={planId}
            onSelectionChange={(key) => {
              const p = published.find((item) => item.id === String(key));
              setPlanId(String(key));
              if (p) {
                setAgreedAmount(String(p.price ?? 0));
                setCurrencyCode(p.currencyCode ?? "EGP");
              }
            }}
            options={planOptions}
          />

          <div style={{ display: "grid", gridTemplateColumns: "1fr 1fr", gap: "0.75rem" }}>
            <TextField
              id="cp-amend-amount"
              label={t("controlPlane:subscriptions.amendModal.agreedAmount")}
              value={agreedAmount}
              onChange={setAgreedAmount}
              inputMode="decimal"
              isRequired
            />
            <TextField
              id="cp-amend-currency"
              label={t("controlPlane:subscriptions.form.currencyCode")}
              value={currencyCode}
              onChange={(val) => setCurrencyCode(val.toUpperCase())}
              isRequired
            />
            <Select
              label={t("controlPlane:subscriptions.form.periodUnit")}
              selectedKey={periodUnit}
              onSelectionChange={(key) =>
                setPeriodUnit(key === "Day" || key === "Year" ? key : "Month")
              }
              options={[
                { id: "Day", label: t("controlPlane:plans.periodUnit.Day") },
                { id: "Month", label: t("controlPlane:plans.periodUnit.Month") },
                { id: "Year", label: t("controlPlane:plans.periodUnit.Year") }
              ]}
            />
            <TextField
              id="cp-amend-period-count"
              label={t("controlPlane:subscriptions.form.periodCount")}
              value={periodCount}
              onChange={setPeriodCount}
              inputMode="numeric"
              isRequired
            />
          </div>

          <TextField
            id="cp-amend-reason"
            label={t("controlPlane:subscriptions.amendModal.reason")}
            value={reason}
            onChange={setReason}
            isRequired
          />

          <div style={{ display: "flex", justifyContent: "flex-end", gap: "0.5rem" }}>
            <Button type="button" variant="secondary" onClick={onClose}>
              {t("common:actions.cancel")}
            </Button>
            <Button type="submit" variant="primary" isLoading={amendMutation.isPending} data-testid="submit-amend-subscription-btn">
              {t("controlPlane:subscriptions.amendModal.submit")}
            </Button>
          </div>
        </form>
      </Dialog>

      <AdminMfaStepUpDialog
        isOpen={Boolean(mfaPending)}
        onClose={() => setMfaPending(null)}
        onVerified={async () => {
          const fn = mfaPending;
          setMfaPending(null);
          if (fn) await fn();
        }}
      />
    </>
  );
}
