import React, { useMemo, useState } from "react";
import { useTranslation } from "react-i18next";
import { useNavigate, useParams } from "react-router-dom";
import { RecordPage, Surface } from "../../../components/pages/index.ts";
import {
  Alert,
  BidiText,
  Button,
  ConfirmDialog,
  Dialog,
  EmptyState,
  ErrorState,
  LoadingState,
  Table,
  TableBody,
  TableCell,
  TableHead,
  TableHeader,
  TableRow
} from "../../../components/primitives/index.ts";
import {
  DateTimeDisplay,
  LocalDateDisplay,
  MoneyDisplay,
  StatusBadge
} from "../../../components/fields/index.ts";
import { ApiError } from "../../../core/api/http-client.ts";
import { useAdminOutletContext } from "../shell/admin-shell.tsx";
import {
  useAddCustomerActivityMutation,
  useAssignCustomerMutation,
  useChangeCustomerStageMutation,
  useControlPlaneAssignees,
  useControlPlaneCustomerProfile,
  useConvertCustomerMutation,
  useReactivateCustomerMutation
} from "../hooks/use-control-plane-queries.ts";
import {
  getControlPlaneErrorMessageKey,
  type ControlPlaneActivityType,
  type ControlPlaneStage,
  type ControlPlaneSubscription,
  type ControlPlaneTrial
} from "../services/control-plane-api.ts";
import { getStageIntent } from "./admin-inquiries-page.tsx";
import { getCustomerStatusIntent } from "./admin-customers-page.tsx";
import { AdminProvisioningDialog } from "../components/admin-provisioning-dialog.tsx";
import {
  AmendSubscriptionDialog,
  ConvertTrialDialog,
  IssueSubscriptionDialog,
  IssueTrialDialog,
  RenewSubscriptionDialog
} from "../components/admin-commercial-dialogs.tsx";
import { AdminCollectionDetailDialog } from "../components/admin-collection-detail-dialog.tsx";
import { AdminCompanyAdminSection } from "../components/admin-company-admin-section.tsx";
import { AdminSetupReadinessSection } from "../components/admin-setup-readiness-section.tsx";
import { AdminSupportAccessSection } from "../components/admin-support-access-section.tsx";

const STAGES: readonly ControlPlaneStage[] = [
  "New",
  "FollowingUp",
  "Interested",
  "Negotiating",
  "Agreed",
  "FollowUpLater",
  "ClosedLost"
];

const ACTIVITY_TYPES: readonly ControlPlaneActivityType[] = [
  "Note",
  "Call",
  "DemoScheduled",
  "FollowUpScheduled"
];

export function AdminCustomerProfilePage(): React.JSX.Element {
  const { customerId } = useParams<{ customerId: string }>();
  const { t } = useTranslation(["controlPlane", "common"]);
  const navigate = useNavigate();
  const { operatorId, permissionFingerprint, hasPermission } = useAdminOutletContext();

  const canRead = hasPermission("control_plane.customer.read");
  const canManage = hasPermission("control_plane.customer.manage");
  const canAssign = hasPermission("control_plane.customer.assign");
  const canReadAssignees = canRead || canAssign || hasPermission("control_plane.operator.manage");

  const profileQuery = useControlPlaneCustomerProfile(
    operatorId,
    permissionFingerprint,
    customerId,
    canRead
  );
  const operatorsQuery = useControlPlaneAssignees(
    operatorId,
    permissionFingerprint,
    canReadAssignees
  );

  const addActivityMutation = useAddCustomerActivityMutation(
    operatorId,
    permissionFingerprint,
    customerId ?? ""
  );
  const assignMutation = useAssignCustomerMutation(
    operatorId,
    permissionFingerprint,
    customerId ?? ""
  );
  const stageMutation = useChangeCustomerStageMutation(
    operatorId,
    permissionFingerprint,
    customerId ?? ""
  );
  const convertMutation = useConvertCustomerMutation(
    operatorId,
    permissionFingerprint,
    customerId ?? ""
  );
  const reactivateMutation = useReactivateCustomerMutation(
    operatorId,
    permissionFingerprint,
    customerId ?? ""
  );

  const [isActivityOpen, setIsActivityOpen] = useState(false);
  const [activityType, setActivityType] = useState<ControlPlaneActivityType>("Call");
  const [activityNote, setActivityNote] = useState("");
  const [followUpAt, setFollowUpAt] = useState("");
  const [activityError, setActivityError] = useState<string | null>(null);

  const [isStageOpen, setIsStageOpen] = useState(false);
  const [nextStage, setNextStage] = useState<ControlPlaneStage>("FollowingUp");
  const [stageNote, setStageNote] = useState("");
  const [stageError, setStageError] = useState<string | null>(null);

  const [isAssignOpen, setIsAssignOpen] = useState(false);
  const [selectedOperatorId, setSelectedOperatorId] = useState("");
  const [assignNote, setAssignNote] = useState("");
  const [assignError, setAssignError] = useState<string | null>(null);

  const [isConvertOpen, setIsConvertOpen] = useState(false);
  const [isReactivateOpen, setIsReactivateOpen] = useState(false);
  const [actionError, setActionError] = useState<string | null>(null);

  const [isProvisionOpen, setIsProvisionOpen] = useState(false);
  const [isIssueTrialOpen, setIsIssueTrialOpen] = useState(false);
  const [isIssueSubOpen, setIsIssueSubOpen] = useState(false);
  const [convertTrialTarget, setConvertTrialTarget] = useState<ControlPlaneTrial | null>(null);
  const [renewSubTarget, setRenewSubTarget] = useState<ControlPlaneSubscription | null>(null);
  const [amendSubTarget, setAmendSubTarget] = useState<ControlPlaneSubscription | null>(null);
  const [collectionSubTarget, setCollectionSubTarget] = useState<ControlPlaneSubscription | null>(null);

  const canProvision = hasPermission("control_plane.provisioning.create");
  const canManageTrials = hasPermission("control_plane.trial.manage");
  const canManageSubs = hasPermission("control_plane.subscription.manage");
  const canReadCollections = hasPermission("control_plane.collection.read");

  const operatorNameById = useMemo(() => {
    const map = new Map<string, string>();
    for (const op of operatorsQuery.data ?? []) {
      map.set(op.identityId, op.name);
    }
    return map;
  }, [operatorsQuery.data]);

  if (profileQuery.isLoading) {
    return <LoadingState message={t("common:states.loading")} />;
  }

  if (profileQuery.isError) {
    const isNotFound = profileQuery.error instanceof ApiError && profileQuery.error.status === 404;
    return (
      <div style={{ padding: "2rem" }}>
        <ErrorState
          title={
            isNotFound
              ? t("controlPlane:customerProfile.notFoundTitle")
              : t("controlPlane:customerProfile.loadError")
          }
          message={
            isNotFound
              ? t("controlPlane:customerProfile.notFoundBody")
              : t("controlPlane:errors.generic")
          }
          onRetry={isNotFound ? undefined : () => void profileQuery.refetch()}
        />
      </div>
    );
  }

  if (!profileQuery.data) {
    return (
      <ErrorState
        title={t("controlPlane:customerProfile.notFoundTitle")}
        message={t("controlPlane:customerProfile.notFoundBody")}
      />
    );
  }

  const profile = profileQuery.data;
  const customer = profile.customer;
  const effectiveTenantId =
    profile.provisioning?.tenantId ??
    profile.subscriptions[0]?.tenantId ??
    profile.trials[0]?.tenantId;
  const effectiveOperationId = profile.provisioning?.operationId;
  const hasActiveAgreement =
    profile.subscriptions.some((s) => s.status === "Active" || s.status === "Scheduled") ||
    profile.trials.some((tr) => tr.status === "Active");

  const assignedOwnerLabel = !customer.assignedOperatorId
    ? t("controlPlane:customerProfile.fields.unassigned")
    : customer.assignedOperatorId === operatorId
      ? t("controlPlane:brand.operatorLabel")
      : operatorNameById.get(customer.assignedOperatorId) ??
        t("controlPlane:brand.operatorLabel");

  const handleAddActivity = async (e: React.FormEvent) => {
    e.preventDefault();
    if (activityType === "FollowUpScheduled" && !followUpAt) {
      setActivityError(t("controlPlane:customerProfile.activityDialog.followUpRequired"));
      return;
    }
    setActivityError(null);
    try {
      await addActivityMutation.mutateAsync({
        expectedVersion: customer.version,
        activityType,
        note: activityNote.trim() || null,
        followUpAt: followUpAt ? new Date(followUpAt).toISOString() : null
      });
      setIsActivityOpen(false);
    } catch (err) {
      setActivityError(t(getControlPlaneErrorMessageKey(err) as never));
    }
  };

  const handleChangeStage = async (e: React.FormEvent) => {
    e.preventDefault();
    setStageError(null);
    try {
      await stageMutation.mutateAsync({
        expectedVersion: customer.version,
        stage: nextStage,
        note: stageNote.trim() || null
      });
      setIsStageOpen(false);
    } catch (err) {
      setStageError(t(getControlPlaneErrorMessageKey(err) as never));
    }
  };

  const handleAssign = async (e: React.FormEvent) => {
    e.preventDefault();
    setAssignError(null);
    try {
      await assignMutation.mutateAsync({
        expectedVersion: customer.version,
        assignedOperatorId: selectedOperatorId || null,
        note: assignNote.trim() || null
      });
      setIsAssignOpen(false);
    } catch (err) {
      setAssignError(t(getControlPlaneErrorMessageKey(err) as never));
    }
  };

  const handleConvert = async () => {
    setActionError(null);
    try {
      await convertMutation.mutateAsync({ expectedVersion: customer.version });
      setIsConvertOpen(false);
    } catch (err) {
      setActionError(t(getControlPlaneErrorMessageKey(err) as never));
      setIsConvertOpen(false);
    }
  };

  const handleReactivate = async () => {
    setActionError(null);
    try {
      await reactivateMutation.mutateAsync({ expectedVersion: customer.version });
      setIsReactivateOpen(false);
    } catch (err) {
      setActionError(t(getControlPlaneErrorMessageKey(err) as never));
      setIsReactivateOpen(false);
    }
  };

  return (
    <div data-testid="admin-customer-profile-page">
      <RecordPage
        title={customer.contactName}
        recordCode={customer.companyName || undefined}
        status={getCustomerStatusIntent(customer.status)}
        statusLabel={t(`controlPlane:enums.status.${customer.status}`, {
          defaultValue: customer.status
        })}
        breadcrumbs={[
          { label: t("controlPlane:nav.dashboard"), href: "/admin" },
          { label: t("controlPlane:nav.customers"), href: "/admin/customers" },
          { label: customer.contactName }
        ]}
        headerActions={
          <div style={{ display: "flex", gap: "0.5rem", flexWrap: "wrap" }}>
            <Button
              variant="secondary"
              size="compact"
              onClick={() => navigate("/admin/customers")}
            >
              {t("controlPlane:customerProfile.backToList")}
            </Button>
            {canAssign ? (
              <Button
                variant="secondary"
                size="compact"
                data-testid="open-assign-operator-btn"
                onClick={() => {
                  setSelectedOperatorId(customer.assignedOperatorId ?? operatorId);
                  setAssignNote("");
                  setAssignError(null);
                  setIsAssignOpen(true);
                }}
              >
                {t("controlPlane:customerProfile.actions.assignOperator")}
              </Button>
            ) : null}
            {canManage ? (
              <>
                <Button
                  variant="secondary"
                  size="compact"
                  data-testid="open-change-stage-btn"
                  onClick={() => {
                    setNextStage(
                      STAGES.includes(customer.stage as ControlPlaneStage)
                        ? (customer.stage as ControlPlaneStage)
                        : "FollowingUp"
                    );
                    setStageNote("");
                    setStageError(null);
                    setIsStageOpen(true);
                  }}
                >
                  {t("controlPlane:customerProfile.actions.changeStage")}
                </Button>
                <Button
                  variant="primary"
                  size="compact"
                  data-testid="open-add-activity-btn"
                  onClick={() => {
                    setActivityType("Call");
                    setActivityNote("");
                    setFollowUpAt("");
                    setActivityError(null);
                    setIsActivityOpen(true);
                  }}
                >
                  {t("controlPlane:customerProfile.actions.addActivity")}
                </Button>
                {customer.status === "Prospect" ? (
                  <Button
                    variant="primary"
                    size="compact"
                    data-testid="open-convert-customer-btn"
                    onClick={() => {
                      setActionError(null);
                      setIsConvertOpen(true);
                    }}
                  >
                    {t("controlPlane:customerProfile.actions.convertProspect")}
                  </Button>
                ) : null}
                {customer.status === "FormerCustomer" ? (
                  <Button
                    variant="primary"
                    size="compact"
                    data-testid="open-reactivate-customer-btn"
                    onClick={() => {
                      setActionError(null);
                      setIsReactivateOpen(true);
                    }}
                  >
                    {t("controlPlane:customerProfile.actions.reactivateCustomer")}
                  </Button>
                ) : null}
              </>
            ) : null}
          </div>
        }
      >
        {actionError ? (
          <Alert variant="danger" title={t("common:states.error")}>
            {actionError}
          </Alert>
        ) : null}

        <div
          style={{
            display: "grid",
            gridTemplateColumns: "repeat(auto-fit, minmax(300px, 1fr))",
            gap: "1rem"
          }}
        >
          <Surface title={t("controlPlane:customerProfile.sections.identity")}>
            <dl style={{ margin: 0, display: "grid", gridTemplateColumns: "auto 1fr", gap: "0.625rem 1rem", fontSize: "0.875rem" }}>
              <dt style={{ color: "var(--color-content-muted)" }}>{t("controlPlane:customerProfile.fields.contactName")}</dt>
              <dd style={{ margin: 0, fontWeight: 600 }}><BidiText>{customer.contactName}</BidiText></dd>
              <dt style={{ color: "var(--color-content-muted)" }}>{t("controlPlane:customerProfile.fields.companyName")}</dt>
              <dd style={{ margin: 0 }}><BidiText>{customer.companyName || "—"}</BidiText></dd>
              <dt style={{ color: "var(--color-content-muted)" }}>{t("controlPlane:customerProfile.fields.email")}</dt>
              <dd style={{ margin: 0 }}><BidiText>{customer.email || "—"}</BidiText></dd>
              <dt style={{ color: "var(--color-content-muted)" }}>{t("controlPlane:customerProfile.fields.phone")}</dt>
              <dd style={{ margin: 0 }}><BidiText>{customer.phone || "—"}</BidiText></dd>
              <dt style={{ color: "var(--color-content-muted)" }}>{t("controlPlane:customerProfile.fields.acquisitionSource")}</dt>
              <dd style={{ margin: 0 }}>
                {t(`controlPlane:enums.source.${customer.acquisitionSource}`, {
                  defaultValue: customer.acquisitionSource
                })}
              </dd>
            </dl>
          </Surface>

          <Surface title={t("controlPlane:customerProfile.sections.commercialState")}>
            <dl style={{ margin: 0, display: "grid", gridTemplateColumns: "auto 1fr", gap: "0.625rem 1rem", fontSize: "0.875rem" }}>
              <dt style={{ color: "var(--color-content-muted)" }}>{t("controlPlane:customerProfile.fields.stage")}</dt>
              <dd style={{ margin: 0 }}>
                <StatusBadge
                  label={t(`controlPlane:enums.stage.${customer.stage}`, {
                    defaultValue: customer.stage
                  })}
                  intent={getStageIntent(customer.stage)}
                />
              </dd>
              <dt style={{ color: "var(--color-content-muted)" }}>{t("controlPlane:customerProfile.fields.status")}</dt>
              <dd style={{ margin: 0 }}>
                <StatusBadge
                  label={t(`controlPlane:enums.status.${customer.status}`, {
                    defaultValue: customer.status
                  })}
                  intent={getCustomerStatusIntent(customer.status)}
                />
              </dd>
              <dt style={{ color: "var(--color-content-muted)" }}>{t("controlPlane:customerProfile.fields.assignedOperator")}</dt>
              <dd style={{ margin: 0 }}>{assignedOwnerLabel}</dd>
              <dt style={{ color: "var(--color-content-muted)" }}>{t("controlPlane:customerProfile.inquiriesSummary")}</dt>
              <dd style={{ margin: 0 }}>{profile.inquiryCount}</dd>
              <dt style={{ color: "var(--color-content-muted)" }}>{t("controlPlane:customerProfile.fields.updatedAt")}</dt>
              <dd style={{ margin: 0 }}><DateTimeDisplay value={customer.updatedAt} /></dd>
            </dl>
          </Surface>
        </div>

        <Surface title={t("controlPlane:customerProfile.sections.activities")}>
          {profile.activities.length === 0 ? (
            <EmptyState
              title={t("controlPlane:customerProfile.activitiesEmpty")}
              description={t("controlPlane:customerProfile.sections.activities")}
            />
          ) : (
            <div style={{ overflowX: "auto" }}>
              <Table>
                <TableHeader>
                  <TableRow>
                    <TableHead>{t("controlPlane:customerProfile.activityDialog.typeLabel")}</TableHead>
                    <TableHead>{t("controlPlane:customerProfile.activityDialog.noteLabel")}</TableHead>
                    <TableHead>{t("controlPlane:customerProfile.activityDialog.followUpAtLabel")}</TableHead>
                    <TableHead>{t("controlPlane:inquiries.columns.createdAt")}</TableHead>
                  </TableRow>
                </TableHeader>
                <TableBody>
                  {profile.activities.map((act) => {
                    const formatActivityValue = (raw: string | null | undefined): string => {
                      if (!raw) return "—";
                      if (act.type === "StageChanged") {
                        return t(`controlPlane:enums.stage.${raw}`, { defaultValue: raw });
                      }
                      if (act.type === "Converted" || act.type === "Reactivated") {
                        return t(`controlPlane:enums.status.${raw}`, { defaultValue: raw });
                      }
                      if (act.type === "AssignmentChanged") {
                        if (raw === operatorId) return t("controlPlane:brand.operatorLabel");
                        return operatorNameById.get(raw) ?? t("controlPlane:brand.operatorLabel");
                      }
                      return raw;
                    };
                    return (
                    <TableRow key={act.id}>
                      <TableCell>
                        <StatusBadge
                          label={t(`controlPlane:enums.activityType.${act.type}`, {
                            defaultValue: act.type
                          })}
                          intent="info"
                        />
                      </TableCell>
                      <TableCell>
                        <BidiText>
                          {act.note ||
                            (act.toValue
                              ? t("controlPlane:customerProfile.transitionSummary", {
                                  from: formatActivityValue(act.fromValue),
                                  to: formatActivityValue(act.toValue)
                                })
                              : "—")}
                        </BidiText>
                      </TableCell>
                      <TableCell>
                        {act.followUpAt ? <DateTimeDisplay value={act.followUpAt} /> : "—"}
                      </TableCell>
                      <TableCell>
                        <DateTimeDisplay value={act.createdAt} />
                      </TableCell>
                    </TableRow>
                    );
                  })}
                </TableBody>
              </Table>
            </div>
          )}
        </Surface>

        <Surface
          title={t("controlPlane:customerProfile.sections.trialsAndSubscriptions")}
          description={t("controlPlane:customerProfile.commercialSummaryNotice")}
          headerActions={
            <div style={{ display: "flex", gap: "0.5rem", flexWrap: "wrap" }}>
              {canProvision && !effectiveOperationId ? (
                <Button
                  variant="secondary"
                  size="compact"
                  data-testid="open-provision-company-btn"
                  onClick={() => setIsProvisionOpen(true)}
                >
                  {t("controlPlane:customerProfile.commercialActions.provisionCompany")}
                </Button>
              ) : null}
              {canManageTrials && effectiveTenantId ? (
                <Button
                  variant="secondary"
                  size="compact"
                  data-testid="open-issue-trial-btn"
                  onClick={() => setIsIssueTrialOpen(true)}
                >
                  {t("controlPlane:customerProfile.commercialActions.issueTrial")}
                </Button>
              ) : null}
              {canManageSubs && effectiveTenantId ? (
                <Button
                  variant="primary"
                  size="compact"
                  data-testid="open-issue-subscription-btn"
                  onClick={() => setIsIssueSubOpen(true)}
                >
                  {t("controlPlane:customerProfile.commercialActions.issueSubscription")}
                </Button>
              ) : null}
            </div>
          }
        >
          {profile.provisioning?.status === "Ready" ? (
            <div style={{ marginBottom: "1rem" }}>
              <Alert variant="success" title={t("controlPlane:provisioning.statusNames.Ready")}>
                {t("controlPlane:customerProfile.commercialActions.companyProvisionedNotice")}
              </Alert>
            </div>
          ) : null}

          <div style={{ display: "flex", flexDirection: "column", gap: "1rem" }}>
            <div>
              <h4 style={{ margin: "0 0 0.5rem", fontSize: "0.875rem" }}>
                {t("controlPlane:customerProfile.trialsSummary")} ({profile.trials.length})
              </h4>
              {profile.trials.length === 0 ? (
                <p style={{ margin: 0, fontSize: "0.8125rem", color: "var(--color-content-muted)" }}>
                  {t("controlPlane:customerProfile.trialsEmpty")}
                </p>
              ) : (
                <div style={{ overflowX: "auto" }}>
                  <Table>
                    <TableHeader>
                      <TableRow>
                        <TableHead>{t("controlPlane:customers.columns.status")}</TableHead>
                        <TableHead>{t("controlPlane:customerProfile.periodLabel")}</TableHead>
                        <TableHead>{t("controlPlane:customerProfile.tenantReferenceLabel")}</TableHead>
                        <TableHead>{t("controlPlane:inquiries.columns.actions")}</TableHead>
                      </TableRow>
                    </TableHeader>
                    <TableBody>
                      {profile.trials.map((tr) => (
                        <TableRow key={tr.id}>
                          <TableCell>
                            <StatusBadge
                              label={t(`controlPlane:enums.termStatus.${tr.status}`, {
                                defaultValue: tr.status
                              })}
                              intent={tr.status === "Active" ? "success" : "neutral"}
                            />
                          </TableCell>
                          <TableCell>
                            <LocalDateDisplay value={tr.startsAt} /> — <LocalDateDisplay value={tr.expiresAt} />
                          </TableCell>
                          <TableCell>
                            <BidiText>{tr.tenantId.slice(0, 8)}</BidiText>
                          </TableCell>
                          <TableCell>
                            {tr.status === "Active" && canManageSubs ? (
                              <Button
                                variant="primary"
                                size="compact"
                                data-testid={`convert-trial-btn-${tr.id}`}
                                onClick={() => setConvertTrialTarget(tr)}
                              >
                                {t("controlPlane:trials.actions.convert")}
                              </Button>
                            ) : null}
                          </TableCell>
                        </TableRow>
                      ))}
                    </TableBody>
                  </Table>
                </div>
              )}
            </div>

            <div>
              <h4 style={{ margin: "0 0 0.5rem", fontSize: "0.875rem" }}>
                {t("controlPlane:customerProfile.subscriptionsSummary")} ({profile.subscriptions.length})
              </h4>
              {profile.subscriptions.length === 0 ? (
                <p style={{ margin: 0, fontSize: "0.8125rem", color: "var(--color-content-muted)" }}>
                  {t("controlPlane:customerProfile.subscriptionsEmpty")}
                </p>
              ) : (
                <div style={{ overflowX: "auto" }}>
                  <Table>
                    <TableHeader>
                      <TableRow>
                        <TableHead>{t("controlPlane:customers.columns.status")}</TableHead>
                        <TableHead>{t("controlPlane:customerProfile.agreedAmountLabel")}</TableHead>
                        <TableHead>{t("controlPlane:customerProfile.periodLabel")}</TableHead>
                        <TableHead>{t("controlPlane:customerProfile.tenantReferenceLabel")}</TableHead>
                        <TableHead>{t("controlPlane:inquiries.columns.actions")}</TableHead>
                      </TableRow>
                    </TableHeader>
                    <TableBody>
                      {profile.subscriptions.map((sub) => (
                        <TableRow key={sub.id}>
                          <TableCell>
                            <StatusBadge
                              label={t(`controlPlane:enums.termStatus.${sub.status}`, {
                                defaultValue: sub.status
                              })}
                              intent={sub.status === "Active" ? "success" : "neutral"}
                            />
                          </TableCell>
                          <TableCell>
                            <MoneyDisplay
                              value={{
                                amount: String(sub.agreedAmount),
                                currency: sub.currencyCode
                              }}
                              displayCurrencyCode
                            />
                          </TableCell>
                          <TableCell>
                            <LocalDateDisplay value={sub.startsAt} /> — <LocalDateDisplay value={sub.validUntil} />
                          </TableCell>
                          <TableCell>
                            <BidiText>{sub.tenantId.slice(0, 8)}</BidiText>
                          </TableCell>
                          <TableCell>
                            <div style={{ display: "flex", gap: "0.4rem", flexWrap: "wrap" }}>
                              {canManageSubs && (sub.status === "Active" || sub.status === "Expired") ? (
                                <Button
                                  variant="secondary"
                                  size="compact"
                                  data-testid={`renew-sub-btn-${sub.id}`}
                                  onClick={() => setRenewSubTarget(sub)}
                                >
                                  {t("controlPlane:subscriptions.actions.renew")}
                                </Button>
                              ) : null}
                              {canManageSubs && (sub.status === "Active" || sub.status === "Scheduled") ? (
                                <Button
                                  variant="secondary"
                                  size="compact"
                                  onClick={() => setAmendSubTarget(sub)}
                                >
                                  {t("controlPlane:subscriptions.actions.amend")}
                                </Button>
                              ) : null}
                              {canReadCollections ? (
                                <Button
                                  variant="secondary"
                                  size="compact"
                                  data-testid={`manage-collections-btn-${sub.id}`}
                                  onClick={() => setCollectionSubTarget(sub)}
                                >
                                  {t("controlPlane:customerProfile.commercialActions.manageCollections")}
                                </Button>
                              ) : null}
                            </div>
                          </TableCell>
                        </TableRow>
                      ))}
                    </TableBody>
                  </Table>
                </div>
              )}
            </div>
          </div>
        </Surface>

        <Dialog
          isOpen={isActivityOpen}
          onClose={addActivityMutation.isPending ? () => undefined : () => setIsActivityOpen(false)}
          title={t("controlPlane:customerProfile.activityDialog.title")}
          size="medium"
        >
          <form onSubmit={(e) => void handleAddActivity(e)} style={{ display: "flex", flexDirection: "column", gap: "1rem" }}>
            <div>
              <label htmlFor="cp-act-type" style={{ display: "block", fontSize: "0.8125rem", fontWeight: 600, marginBottom: "0.25rem" }}>
                {t("controlPlane:customerProfile.activityDialog.typeLabel")}
              </label>
              <select
                id="cp-act-type"
                value={activityType}
                onChange={(e) => setActivityType(e.target.value as ControlPlaneActivityType)}
                disabled={addActivityMutation.isPending}
                style={{
                  width: "100%",
                  padding: "0.5rem 0.75rem",
                  borderRadius: "var(--radius-md)",
                  border: "1px solid var(--color-border-strong)",
                  background: "var(--color-surface-card)"
                }}
              >
                {ACTIVITY_TYPES.map((type) => (
                  <option key={type} value={type}>
                    {t(`controlPlane:enums.activityType.${type}`)}
                  </option>
                ))}
              </select>
            </div>

            {activityType === "FollowUpScheduled" || activityType === "DemoScheduled" ? (
              <div>
                <label htmlFor="cp-act-followup" style={{ display: "block", fontSize: "0.8125rem", fontWeight: 600, marginBottom: "0.25rem" }}>
                  {t("controlPlane:customerProfile.activityDialog.followUpAtLabel")}
                  {activityType === "FollowUpScheduled" ? " *" : ""}
                </label>
                <input
                  id="cp-act-followup"
                  type="datetime-local"
                  value={followUpAt}
                  onChange={(e) => setFollowUpAt(e.target.value)}
                  disabled={addActivityMutation.isPending}
                  style={{
                    width: "100%",
                    padding: "0.5rem 0.75rem",
                    borderRadius: "var(--radius-md)",
                    border: "1px solid var(--color-border-strong)",
                    boxSizing: "border-box"
                  }}
                />
              </div>
            ) : null}

            <div>
              <label htmlFor="cp-act-note" style={{ display: "block", fontSize: "0.8125rem", fontWeight: 600, marginBottom: "0.25rem" }}>
                {t("controlPlane:customerProfile.activityDialog.noteLabel")}
              </label>
              <textarea
                id="cp-act-note"
                rows={3}
                value={activityNote}
                onChange={(e) => setActivityNote(e.target.value)}
                disabled={addActivityMutation.isPending}
                style={{
                  width: "100%",
                  padding: "0.5rem 0.75rem",
                  borderRadius: "var(--radius-md)",
                  border: "1px solid var(--color-border-strong)",
                  boxSizing: "border-box",
                  resize: "vertical"
                }}
              />
            </div>

            {activityError ? (
              <Alert variant="danger" title={t("common:states.error")}>
                {activityError}
              </Alert>
            ) : null}

            <div style={{ display: "flex", justifyContent: "flex-end", gap: "0.75rem" }}>
              <Button type="button" variant="secondary" onClick={() => setIsActivityOpen(false)} disabled={addActivityMutation.isPending}>
                {t("common:actions.cancel")}
              </Button>
              <Button type="submit" variant="primary" isLoading={addActivityMutation.isPending} data-testid="submit-activity-btn">
                {t("controlPlane:customerProfile.activityDialog.submit")}
              </Button>
            </div>
          </form>
        </Dialog>

        <Dialog
          isOpen={isStageOpen}
          onClose={stageMutation.isPending ? () => undefined : () => setIsStageOpen(false)}
          title={t("controlPlane:customerProfile.stageDialog.title")}
          size="small"
        >
          <form onSubmit={(e) => void handleChangeStage(e)} style={{ display: "flex", flexDirection: "column", gap: "1rem" }}>
            <div>
              <label htmlFor="cp-stage-select" style={{ display: "block", fontSize: "0.8125rem", fontWeight: 600, marginBottom: "0.25rem" }}>
                {t("controlPlane:customerProfile.stageDialog.stageLabel")}
              </label>
              <select
                id="cp-stage-select"
                value={nextStage}
                onChange={(e) => setNextStage(e.target.value as ControlPlaneStage)}
                disabled={stageMutation.isPending}
                style={{
                  width: "100%",
                  padding: "0.5rem 0.75rem",
                  borderRadius: "var(--radius-md)",
                  border: "1px solid var(--color-border-strong)",
                  background: "var(--color-surface-card)"
                }}
              >
                {STAGES.map((st) => (
                  <option key={st} value={st}>
                    {t(`controlPlane:enums.stage.${st}`)}
                  </option>
                ))}
              </select>
            </div>

            <div>
              <label htmlFor="cp-stage-note" style={{ display: "block", fontSize: "0.8125rem", fontWeight: 600, marginBottom: "0.25rem" }}>
                {t("controlPlane:customerProfile.stageDialog.noteLabel")}
              </label>
              <textarea
                id="cp-stage-note"
                rows={2}
                value={stageNote}
                onChange={(e) => setStageNote(e.target.value)}
                disabled={stageMutation.isPending}
                style={{
                  width: "100%",
                  padding: "0.5rem 0.75rem",
                  borderRadius: "var(--radius-md)",
                  border: "1px solid var(--color-border-strong)",
                  boxSizing: "border-box",
                  resize: "vertical"
                }}
              />
            </div>

            {stageError ? (
              <Alert variant="danger" title={t("common:states.error")}>
                {stageError}
              </Alert>
            ) : null}

            <div style={{ display: "flex", justifyContent: "flex-end", gap: "0.75rem" }}>
              <Button type="button" variant="secondary" onClick={() => setIsStageOpen(false)} disabled={stageMutation.isPending}>
                {t("common:actions.cancel")}
              </Button>
              <Button type="submit" variant="primary" isLoading={stageMutation.isPending} data-testid="submit-stage-btn">
                {t("controlPlane:customerProfile.stageDialog.submit")}
              </Button>
            </div>
          </form>
        </Dialog>

        <Dialog
          isOpen={isAssignOpen}
          onClose={assignMutation.isPending ? () => undefined : () => setIsAssignOpen(false)}
          title={t("controlPlane:customerProfile.assignDialog.title")}
          size="small"
        >
          <form onSubmit={(e) => void handleAssign(e)} style={{ display: "flex", flexDirection: "column", gap: "1rem" }}>
            <div>
              <label htmlFor="cp-assign-operator" style={{ display: "block", fontSize: "0.8125rem", fontWeight: 600, marginBottom: "0.25rem" }}>
                {t("controlPlane:customerProfile.assignDialog.operatorLabel")}
              </label>
              <select
                id="cp-assign-operator"
                value={selectedOperatorId}
                onChange={(e) => setSelectedOperatorId(e.target.value)}
                disabled={assignMutation.isPending}
                style={{
                  width: "100%",
                  padding: "0.5rem 0.75rem",
                  borderRadius: "var(--radius-md)",
                  border: "1px solid var(--color-border-strong)",
                  background: "var(--color-surface-card)"
                }}
              >
                <option value="">{t("controlPlane:customerProfile.assignDialog.unassignOption")}</option>
                <option value={operatorId}>{t("controlPlane:customerProfile.assignDialog.assignToMeOption")}</option>
                {(operatorsQuery.data ?? [])
                  .filter((op) => op.identityId !== operatorId)
                  .map((op) => (
                    <option key={op.identityId} value={op.identityId}>
                      {op.name}
                    </option>
                  ))}
              </select>
            </div>

            <div>
              <label htmlFor="cp-assign-note" style={{ display: "block", fontSize: "0.8125rem", fontWeight: 600, marginBottom: "0.25rem" }}>
                {t("controlPlane:customerProfile.assignDialog.noteLabel")}
              </label>
              <textarea
                id="cp-assign-note"
                rows={2}
                value={assignNote}
                onChange={(e) => setAssignNote(e.target.value)}
                disabled={assignMutation.isPending}
                style={{
                  width: "100%",
                  padding: "0.5rem 0.75rem",
                  borderRadius: "var(--radius-md)",
                  border: "1px solid var(--color-border-strong)",
                  boxSizing: "border-box",
                  resize: "vertical"
                }}
              />
            </div>

            {assignError ? (
              <Alert variant="danger" title={t("common:states.error")}>
                {assignError}
              </Alert>
            ) : null}

            <div style={{ display: "flex", justifyContent: "flex-end", gap: "0.75rem" }}>
              <Button type="button" variant="secondary" onClick={() => setIsAssignOpen(false)} disabled={assignMutation.isPending}>
                {t("common:actions.cancel")}
              </Button>
              <Button type="submit" variant="primary" isLoading={assignMutation.isPending} data-testid="submit-assign-btn">
                {t("controlPlane:customerProfile.assignDialog.submit")}
              </Button>
            </div>
          </form>
        </Dialog>

        <ConfirmDialog
          isOpen={isConvertOpen}
          onOpenChange={setIsConvertOpen}
          onConfirm={() => void handleConvert()}
          title={t("controlPlane:customerProfile.confirmConvert.title")}
          description={t("controlPlane:customerProfile.confirmConvert.description")}
          confirmLabel={t("controlPlane:customerProfile.confirmConvert.confirmLabel")}
          variant="primary"
          isPending={convertMutation.isPending}
        />

        <ConfirmDialog
          isOpen={isReactivateOpen}
          onOpenChange={setIsReactivateOpen}
          onConfirm={() => void handleReactivate()}
          title={t("controlPlane:customerProfile.confirmReactivate.title")}
          description={t("controlPlane:customerProfile.confirmReactivate.description")}
          confirmLabel={t("controlPlane:customerProfile.confirmReactivate.confirmLabel")}
          variant="primary"
          isPending={reactivateMutation.isPending}
        />

        <AdminCompanyAdminSection
          customer={customer}
          provisioning={profile.provisioning}
          tenantId={effectiveTenantId}
          hasActiveAgreement={hasActiveAgreement}
          onOpenProvisioning={() => setIsProvisionOpen(true)}
        />

        <AdminSetupReadinessSection tenantId={effectiveTenantId} />

        <AdminSupportAccessSection tenantId={effectiveTenantId} />

        <AdminProvisioningDialog
          isOpen={isProvisionOpen}
          onClose={() => setIsProvisionOpen(false)}
          customer={customer}
          existingOperationId={effectiveOperationId}
          onProvisioned={() => {
            void profileQuery.refetch();
          }}
        />

        <IssueTrialDialog
          isOpen={isIssueTrialOpen}
          onClose={() => setIsIssueTrialOpen(false)}
          customerId={customer.id}
          tenantId={effectiveTenantId}
        />

        <IssueSubscriptionDialog
          isOpen={isIssueSubOpen}
          onClose={() => setIsIssueSubOpen(false)}
          customerId={customer.id}
          tenantId={effectiveTenantId}
        />

        <ConvertTrialDialog
          trial={convertTrialTarget}
          onClose={() => setConvertTrialTarget(null)}
        />

        <RenewSubscriptionDialog
          subscription={renewSubTarget}
          onClose={() => setRenewSubTarget(null)}
        />

        <AmendSubscriptionDialog
          subscription={amendSubTarget}
          onClose={() => setAmendSubTarget(null)}
        />

        <AdminCollectionDetailDialog
          subscription={collectionSubTarget}
          customerLabel={customer.companyName || customer.contactName}
          onClose={() => setCollectionSubTarget(null)}
        />
      </RecordPage>
    </div>
  );
}
