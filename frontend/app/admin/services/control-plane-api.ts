import { ApiError, httpClient } from "../../../core/api/http-client.ts";

export interface ControlPlaneSession {
  readonly operatorId: string;
  readonly permissions: readonly string[];
}

export interface ControlPlaneOverdueByCurrency {
  readonly currencyCode: string;
  readonly outstandingAmount: number;
}

export interface ControlPlaneDashboardSnapshot {
  readonly asOf: string;
  readonly openProspects: number;
  readonly newInquiries30Days: number;
  readonly activeTrials: number;
  readonly activeSubscriptions: number;
  readonly overdueByCurrency: readonly ControlPlaneOverdueByCurrency[];
  readonly blockedTenants: number;
  readonly provisioningNeedsAttention: number;
}

export interface ControlPlaneOperatorAlert {
  readonly id: string;
  readonly type: string;
  readonly subjectId: string;
  readonly messageKey: string;
  readonly createdAt: string;
  readonly readAt?: string | null;
}

export interface ControlPlaneOperatorAlertPage {
  readonly items: readonly ControlPlaneOperatorAlert[];
  readonly unreadCount: number;
  readonly page: number;
  readonly pageSize: number;
}

export type ControlPlaneRequestType = "Contact" | "Demo" | "Trial";
export type ControlPlaneStage =
  | "New"
  | "FollowingUp"
  | "Interested"
  | "Negotiating"
  | "Agreed"
  | "FollowUpLater"
  | "ClosedLost";
export type ControlPlaneCustomerStatus = "Prospect" | "Customer" | "FormerCustomer";
export type ControlPlaneActivityType =
  | "Note"
  | "Call"
  | "DemoScheduled"
  | "FollowUpScheduled";

export interface ControlPlaneInquirySummary {
  readonly id: string;
  readonly customerId: string;
  readonly contactName: string;
  readonly companyName?: string | null;
  readonly email?: string | null;
  readonly phone?: string | null;
  readonly requestType: ControlPlaneRequestType | string;
  readonly note?: string | null;
  readonly stage: ControlPlaneStage | string;
  readonly assignedOperatorId?: string | null;
  readonly assignedOperatorName?: string | null;
  readonly duplicateCandidateCount: number;
  readonly createdAt: string;
}

export interface ControlPlaneInquiryPage {
  readonly items: readonly ControlPlaneInquirySummary[];
  readonly totalCount: number;
  readonly page: number;
  readonly pageSize: number;
}

export interface ControlPlaneCustomerSummary {
  readonly id: string;
  readonly contactName: string;
  readonly companyName?: string | null;
  readonly email?: string | null;
  readonly phone?: string | null;
  readonly acquisitionSource: string;
  readonly stage: ControlPlaneStage | string;
  readonly status: ControlPlaneCustomerStatus | string;
  readonly assignedOperatorId?: string | null;
  readonly assignedOperatorName?: string | null;
  readonly updatedAt: string;
  readonly version: number;
}

export interface ControlPlaneCustomerPage {
  readonly items: readonly ControlPlaneCustomerSummary[];
  readonly totalCount: number;
  readonly page: number;
  readonly pageSize: number;
}

export interface ControlPlaneCustomerActivity {
  readonly id: string;
  readonly actorIdentityId: string;
  readonly type: string;
  readonly note?: string | null;
  readonly followUpAt?: string | null;
  readonly fromValue?: string | null;
  readonly toValue?: string | null;
  readonly createdAt: string;
}

export interface ControlPlaneTrial {
  readonly id: string;
  readonly customerId: string;
  readonly tenantId: string;
  readonly planId: string;
  readonly planVersion: number;
  readonly startsAt: string;
  readonly expiresAt: string;
  readonly status: string;
  readonly version: number;
  readonly customerName?: string | null;
  readonly planName?: string | null;
  readonly planNameAr?: string | null;
}

export interface ControlPlaneSubscription {
  readonly id: string;
  readonly customerId: string;
  readonly tenantId: string;
  readonly planId: string;
  readonly planVersion: number;
  readonly startsAt: string;
  readonly validUntil: string;
  readonly agreedAmount: number;
  readonly currencyCode: string;
  readonly status: string;
  readonly version: number;
  readonly nextRenewalStartsAt?: string | null;
  readonly nextRenewalValidUntil?: string | null;
  readonly customerName?: string | null;
  readonly planName?: string | null;
  readonly planNameAr?: string | null;
}

export type ControlPlaneGrantType = "Module" | "Feature" | "Limit";
export type ControlPlanePlanVisibility = "Public" | "Private";
export type ControlPlanePeriodUnit = "Day" | "Month" | "Year";
export type ControlPlanePaymentMethod = "Cash" | "BankTransfer" | "Card" | "Other";

export interface ControlPlaneGrant {
  readonly type: ControlPlaneGrantType | string;
  readonly key: string;
  readonly limit?: number | null;
}

export interface ControlPlanePlan {
  readonly id: string;
  readonly code: string;
  readonly name: string;
  readonly visibility: ControlPlanePlanVisibility | string;
  readonly active: boolean;
  readonly publishedVersion?: number | null;
  readonly price?: number | null;
  readonly currencyCode?: string | null;
  readonly periodUnit?: ControlPlanePeriodUnit | string | null;
  readonly periodCount?: number | null;
  readonly version: number;
  readonly nameAr?: string | null;
  readonly descriptionEn?: string | null;
  readonly descriptionAr?: string | null;
  readonly displayOrder: number;
  readonly grants?: readonly ControlPlaneGrant[] | null;
}

export interface PlanListParams {
  readonly active?: boolean | undefined;
  readonly visibility?: ControlPlanePlanVisibility | string | undefined;
  readonly publishedOnly?: boolean | undefined;
  readonly search?: string | undefined;
  readonly page?: number | undefined;
  readonly pageSize?: number | undefined;
}

export interface ControlPlanePlanVersion {
  readonly planId: string;
  readonly version: number;
  readonly name: string;
  readonly visibility: ControlPlanePlanVisibility | string;
  readonly price: number;
  readonly currencyCode: string;
  readonly periodUnit: ControlPlanePeriodUnit | string;
  readonly periodCount: number;
  readonly status: string;
  readonly grants: readonly ControlPlaneGrant[];
  readonly createdAt: string;
  readonly createdBy: string;
  readonly nameAr?: string | null;
  readonly descriptionEn?: string | null;
  readonly descriptionAr?: string | null;
  readonly displayOrder: number;
}

export interface SaveControlPlanePlanRequest {
  readonly code: string;
  readonly name: string;
  readonly visibility: ControlPlanePlanVisibility;
  readonly active: boolean;
  readonly price: number;
  readonly currencyCode: string;
  readonly periodUnit: ControlPlanePeriodUnit;
  readonly periodCount: number;
  readonly grants: readonly ControlPlaneGrant[];
  readonly expectedVersion: number;
  readonly nameAr?: string | null;
  readonly descriptionEn?: string | null;
  readonly descriptionAr?: string | null;
  readonly displayOrder: number;
}

export interface ModuleRegistryItem {
  readonly id: string;
  readonly version: string;
  readonly layer: string;
  readonly type: string;
  readonly purchasable: boolean;
  readonly scope: string;
  readonly dependencies: {
    readonly hard: readonly string[];
    readonly soft: readonly string[];
  };
}

export interface ControlPlaneProvisioningRequest {
  readonly tenantSlug: string;
  readonly tenantName: string;
  readonly loginDomain: string;
  readonly legalName: string;
  readonly countryCode: string;
  readonly currencyCode: string;
  readonly timeZone: string;
  readonly locale: string;
  readonly branchCode: string;
  readonly branchName: string;
  readonly administratorName: string;
  readonly administratorEmailPrefix: string;
  readonly customerId?: string | null;
}

export interface ControlPlaneProvisioningStep {
  readonly key: string;
  readonly status: string;
  readonly attempts: number;
  readonly completedAt?: string | null;
  readonly failureCode?: string | null;
}

export interface ControlPlaneProvisioningOperation {
  readonly id: string;
  readonly tenantId: string;
  readonly legalEntityId: string;
  readonly branchId: string;
  readonly status: string;
  readonly failureCode?: string | null;
  readonly version: number;
  readonly temporaryPassword?: string | null;
  readonly steps?: readonly ControlPlaneProvisioningStep[] | null;
  readonly customerId?: string | null;
}

export interface ControlPlaneTrialSettings {
  readonly defaultDurationDays: number;
  readonly version: number;
  readonly changedBy: string;
  readonly changedAt: string;
}

export interface SetControlPlaneTrialSettingsRequest {
  readonly defaultDurationDays: number;
  readonly expectedVersion: number;
}

export interface IssueControlPlaneTrialRequest {
  readonly customerId: string;
  readonly tenantId: string;
  readonly planId: string;
  readonly planVersion: number;
  readonly startsAt: string;
  readonly expiresAt: string;
  readonly overrideGrants?: readonly ControlPlaneGrant[] | null;
  readonly idempotencyKey: string;
}

export interface ExtendControlPlaneTrialRequest {
  readonly expectedVersion: number;
  readonly expiresAt: string;
  readonly reason: string;
}

export interface EndControlPlaneTrialRequest {
  readonly expectedVersion: number;
  readonly reason: string;
}

export interface IssueControlPlaneSubscriptionRequest {
  readonly customerId: string;
  readonly tenantId: string;
  readonly planId: string;
  readonly planVersion: number;
  readonly startsAt: string;
  readonly validUntil: string;
  readonly agreedAmount: number;
  readonly currencyCode: string;
  readonly periodUnit: ControlPlanePeriodUnit;
  readonly periodCount: number;
  readonly idempotencyKey: string;
}

export interface ConvertControlPlaneTrialRequest {
  readonly expectedVersion: number;
  readonly subscription: IssueControlPlaneSubscriptionRequest;
}

export interface TransitionControlPlaneSubscriptionRequest {
  readonly expectedVersion: number;
  readonly reason: string;
}

export interface RenewControlPlaneSubscriptionRequest {
  readonly expectedVersion: number;
  readonly startsAt: string;
  readonly validUntil: string;
  readonly agreedAmount: number;
  readonly currencyCode: string;
  readonly periodUnit: ControlPlanePeriodUnit;
  readonly periodCount: number;
  readonly idempotencyKey: string;
  readonly reason: string;
}

export interface AmendControlPlaneSubscriptionRequest {
  readonly expectedVersion: number;
  readonly planId: string;
  readonly planVersion: number;
  readonly agreedAmount: number;
  readonly currencyCode: string;
  readonly periodUnit: ControlPlanePeriodUnit;
  readonly periodCount: number;
  readonly reason: string;
}

export interface CollectionInstallmentRequest {
  readonly dueAt: string;
  readonly amount: number;
}

export interface AmendCollectionScheduleRequest {
  readonly expectedVersion: number;
  readonly installments: readonly CollectionInstallmentRequest[];
  readonly reason: string;
}

export interface CollectionReceiptAllocation {
  readonly installmentId: string;
  readonly amount: number;
}

export interface RecordCollectionReceiptRequest {
  readonly amount: number;
  readonly currencyCode: string;
  readonly receivedAt: string;
  readonly paymentMethod: ControlPlanePaymentMethod;
  readonly reference?: string | null;
  readonly note?: string | null;
  readonly allocations: readonly CollectionReceiptAllocation[];
  readonly idempotencyKey: string;
}

export interface CollectionInstallment {
  readonly id: string;
  readonly sequence: number;
  readonly dueAt: string;
  readonly amount: number;
  readonly paidAmount: number;
  readonly status: string;
}

export interface CollectionReceipt {
  readonly id: string;
  readonly subscriptionId: string;
  readonly amount: number;
  readonly currencyCode: string;
  readonly receivedAt: string;
  readonly paymentMethod: string;
  readonly reference?: string | null;
  readonly status: string;
  readonly version: number;
}

export interface ControlPlaneCollectionSummary {
  readonly subscriptionId: string;
  readonly customerId: string;
  readonly customerName: string;
  readonly planName: string;
  readonly currencyCode: string;
  readonly agreedAmount: number;
  readonly collectedAmount: number;
  readonly outstandingAmount: number;
  readonly dueAt: string | null;
  readonly status: string;
  readonly installments: readonly CollectionInstallment[];
}

export interface ControlPlaneCollectionDetail {
  readonly subscriptionId: string;
  readonly installments: readonly CollectionInstallment[];
  readonly receipts: readonly CollectionReceipt[];
  readonly collectedAmount: number;
  readonly outstandingAmount: number;
  readonly subscriptionVersion: number;
}

export interface ControlPlaneReceiptReversalRequest {
  readonly expectedVersion: number;
  readonly reason: string;
}

export interface ControlPlaneReminderPolicy {
  readonly reminderDaysBeforeDue: readonly number[];
  readonly recipientOperatorIds: readonly string[];
  readonly version: number;
  readonly changedBy: string;
  readonly changedAt: string;
}

export interface SetControlPlaneReminderPolicyRequest {
  readonly expectedVersion: number;
  readonly reminderDaysBeforeDue: readonly number[];
  readonly recipientOperatorIds: readonly string[];
  readonly reason: string;
}

export interface TrialListParams {
  readonly status?: string | undefined;
  readonly customerId?: string | undefined;
  readonly page?: number | undefined;
  readonly pageSize?: number | undefined;
}

export interface SubscriptionListParams {
  readonly status?: string | undefined;
  readonly customerId?: string | undefined;
  readonly page?: number | undefined;
  readonly pageSize?: number | undefined;
}

export interface CollectionListParams {
  readonly status?: string | undefined;
  readonly dueBefore?: string | undefined;
  readonly currencyCode?: string | undefined;
  readonly page?: number | undefined;
  readonly pageSize?: number | undefined;
}

export interface ControlPlaneCustomerProvisioningSummary {
  readonly operationId: string;
  readonly tenantId: string;
  readonly legalEntityId: string;
  readonly branchId: string;
  readonly status: string;
  readonly failureCode?: string | null;
  readonly version: number;
  readonly updatedAt: string;
}

export interface ControlPlaneCustomerProfile {
  readonly customer: ControlPlaneCustomerSummary;
  readonly activities: readonly ControlPlaneCustomerActivity[];
  readonly inquiryCount: number;
  readonly trials: readonly ControlPlaneTrial[];
  readonly subscriptions: readonly ControlPlaneSubscription[];
  readonly provisioning?: ControlPlaneCustomerProvisioningSummary | null;
}

export interface ControlPlaneAccessRestriction {
  readonly tenantId: string;
  readonly status: "Allowed" | "Blocked" | string;
  readonly reason: string;
  readonly changedBy: string;
  readonly changedAt: string;
  readonly version: number;
}

export interface SetControlPlaneAccessRestrictionRequest {
  readonly expectedVersion: number;
  readonly blocked: boolean;
  readonly reason: string;
}

export interface ControlPlaneAccessRestrictionResult {
  readonly restriction: ControlPlaneAccessRestriction;
  readonly revokedWebSessions: number;
  readonly revokedMobileSessions: number;
  readonly revokedSupportGrants: number;
}

export interface ControlPlaneCustomerOffboardingRequest {
  readonly expectedVersion: number;
  readonly tenantId: string;
  readonly reason: string;
}

export interface TenantSetupReadinessFact {
  readonly applicability: string;
  readonly status: string;
  readonly evidenceOwner: string;
  readonly activeMembershipCount?: number | null;
  readonly activeAdministratorCount?: number | null;
  readonly credentialReadyAdministratorCount?: number | null;
  readonly configuredSequenceCount?: number | null;
  readonly configuredSettingCount?: number | null;
  readonly missing?: readonly string[] | null;
}

export interface TenantSetupReadinessOwnerRow {
  readonly owner: string;
  readonly legalEntityId: string;
  readonly applicability: string;
  readonly status: string;
  readonly configuredRecordCount?: number | null;
  readonly missing?: readonly string[] | null;
}

export interface TenantSetupReadinessByEntity {
  readonly legalEntityId: string;
  readonly owners: readonly TenantSetupReadinessOwnerRow[];
}

export interface TenantModuleInstanceSummary {
  readonly id: string;
  readonly moduleId: string;
  readonly scopeType: string;
  readonly scopeId?: string | null;
  readonly status: string;
  readonly version: number;
  readonly updatedAt?: string | null;
}

export interface TenantSetupReadinessResponse {
  readonly tenant: {
    readonly tenantId: string;
    readonly slug: string;
    readonly displayName: string;
    readonly status: string;
  };
  readonly organizationReady: boolean;
  readonly legalEntityCount: number;
  readonly branchCount: number;
  readonly setupReadiness: {
    readonly company: TenantSetupReadinessFact;
    readonly identityMembership: TenantSetupReadinessFact;
    readonly identity: TenantSetupReadinessFact;
    readonly numbering: TenantSetupReadinessFact;
    readonly platformSettings: TenantSetupReadinessFact;
    readonly ledger: readonly TenantSetupReadinessOwnerRow[];
    readonly byLegalEntity: readonly TenantSetupReadinessByEntity[];
  };
  readonly moduleInstances: readonly TenantModuleInstanceSummary[];
  readonly entitlement?: {
    readonly snapshotVersion: number;
    readonly issuedAt: string;
    readonly validUntil: string;
    readonly isValid: boolean;
    readonly modules: readonly string[];
    readonly features: readonly string[];
    readonly limits?: Readonly<Record<string, number>> | null;
  } | null;
}

export interface ControlPlaneSupportAccessGrant {
  readonly id: string;
  readonly tenantId: string;
  readonly supportActorId: string;
  readonly reason: string;
  readonly approvedBy?: string | null;
  readonly expiresAt: string;
  readonly status: string;
  readonly createdAt: string;
}

export interface ControlPlaneSupportAccessListResponse {
  readonly accessScope: string;
  readonly permissions: readonly string[];
  readonly grants: {
    readonly items: readonly ControlPlaneSupportAccessGrant[];
    readonly totalCount?: number | null;
    readonly page: number;
    readonly pageSize: number;
  } | readonly ControlPlaneSupportAccessGrant[];
}

export interface ControlPlaneSupportAccessMutationResponse {
  readonly grant: ControlPlaneSupportAccessGrant;
  readonly accessScope: string;
  readonly permissions: readonly string[];
}

export interface ControlPlaneSupportAccessRequest {
  readonly reason: string;
  readonly expiresAt: string;
}

export interface ControlPlaneSupportCaseSummary {
  readonly id: string;
  readonly number: string;
  readonly subject: string;
  readonly status: string;
  readonly priority: string;
  readonly severity: string;
  readonly customerPartyId?: string | null;
  readonly assignedAgentId?: string | null;
  readonly assignedAgentName?: string | null;
  readonly createdAt: string;
  readonly updatedAt: string;
}

export interface ControlPlaneSupportCasePage {
  readonly items: readonly ControlPlaneSupportCaseSummary[];
  readonly totalCount: number;
  readonly page: number;
  readonly pageSize: number;
}

export interface ControlPlaneSupportMessage {
  readonly id: string;
  readonly visibility: string;
  readonly authorType: string;
  readonly authorName?: string | null;
  readonly text: string;
  readonly createdAt: string;
}

export interface ControlPlaneSupportCaseDetails {
  readonly case: ControlPlaneSupportCaseSummary;
  readonly customerVisibleMessages: readonly ControlPlaneSupportMessage[];
}

export interface OperatorListParams {
  readonly search?: string | undefined;
  readonly status?: string | undefined;
  readonly page?: number | undefined;
  readonly pageSize?: number | undefined;
}

export interface UpdateControlPlaneOperatorPermissionsRequest {
  readonly expectedVersion: number;
  readonly permissionCodes: readonly string[];
  readonly status: "Active" | "Suspended" | "Revoked";
  readonly reason: string;
}

export interface UpdateControlPlaneOperatorPermissionsResponse {
  readonly operatorId: string;
  readonly version: number;
  readonly status: string;
  readonly permissions: readonly string[];
}

export interface ControlPlaneJobStatus {
  readonly jobKey: string;
  readonly status: string;
  readonly lastStartedAt?: string | null;
  readonly lastCompletedAt?: string | null;
  readonly lastSucceededAt?: string | null;
  readonly consecutiveFailures: number;
  readonly lastFailureCode?: string | null;
  readonly version: number;
}

export interface ControlPlaneTenantCommercialSummary {
  readonly kind: string;
  readonly status: string;
  readonly planName: string;
  readonly planNameAr?: string | null;
  readonly startsAt: string;
  readonly validUntil: string;
  readonly agreedAmount?: number | null;
  readonly currencyCode?: string | null;
  readonly tenantId?: string | null;
}

export interface UpdateControlPlaneTenantContactRequest {
  readonly expectedVersion: number;
  readonly contactName: string;
  readonly email?: string | null;
  readonly phone?: string | null;
}

export interface TenantExportDatasetResult {
  readonly datasetCode: string;
  readonly ownerModule: string;
  readonly recordCount: number;
  readonly byteCount: number;
  readonly sha256: string;
  readonly status: string;
  readonly failureCode?: string | null;
}

export interface TenantDataExportJob {
  readonly id: string;
  readonly tenantId: string;
  readonly requestedBy: string;
  readonly status: string;
  readonly attempt: number;
  readonly requestedAt: string;
  readonly completedAt?: string | null;
  readonly fileId?: string | null;
  readonly fileSize?: number | null;
  readonly sha256?: string | null;
  readonly coverage: readonly TenantExportDatasetResult[];
  readonly failureCode?: string | null;
}

export interface ControlPlaneOperatorAssignee {
  readonly identityId: string;
  readonly name: string;
}

export interface ControlPlaneOperatorAssigneePage {
  readonly items: readonly ControlPlaneOperatorAssignee[];
  readonly page: number;
  readonly pageSize: number;
  readonly totalCount: number;
}

export interface ControlPlaneOperatorSummary {
  readonly identityId: string;
  readonly name: string;
  readonly email: string;
  readonly operatorStatus: string;
  readonly identityStatus: string;
  readonly permissionVersion: number;
  readonly permissionCodes: readonly string[];
}

export interface ControlPlaneOperatorPage {
  readonly items: readonly ControlPlaneOperatorSummary[];
  readonly page: number;
  readonly pageSize: number;
  readonly totalCount: number;
}

export interface ControlPlaneOperatorCandidate {
  readonly identityId: string;
  readonly name: string;
  readonly email: string;
}

export interface ControlPlaneOperatorCandidatePage {
  readonly items: readonly ControlPlaneOperatorCandidate[];
  readonly page: number;
  readonly pageSize: number;
  readonly totalCount: number;
}

export interface ControlPlaneOperatorHistoryItem {
  readonly id: string;
  readonly action: string;
  readonly actorName: string;
  readonly targetName: string;
  readonly occurredAt: string;
  readonly reason: string;
  readonly beforeStatus: string | null;
  readonly afterStatus: string | null;
  readonly beforePermissions: readonly string[];
  readonly afterPermissions: readonly string[];
}

export interface ControlPlaneOperatorHistoryPage {
  readonly items: readonly ControlPlaneOperatorHistoryItem[];
  readonly page: number;
  readonly pageSize: number;
  readonly totalCount: number;
}

export interface CreateControlPlaneOperatorRequest {
  readonly name: string;
  readonly emailPrefix: string;
  readonly permissionCodes: readonly string[];
  readonly reason: string;
}

export interface CreatedControlPlaneOperator {
  readonly id: string;
  readonly name: string;
  readonly email: string;
  readonly temporaryPassword: string;
  readonly version: number;
  readonly status: string;
  readonly permissionCodes: readonly string[];
  readonly assignmentPending: boolean;
}

export interface CreateControlPlaneCustomerRequest {
  readonly contactName: string;
  readonly companyName?: string | null;
  readonly email?: string | null;
  readonly phone?: string | null;
  readonly acquisitionSource: string;
  readonly note?: string | null;
}

export interface ControlPlaneActivityRequest {
  readonly expectedVersion: number;
  readonly activityType: ControlPlaneActivityType;
  readonly note?: string | null;
  readonly followUpAt?: string | null;
}

export interface ControlPlaneStageRequest {
  readonly expectedVersion: number;
  readonly stage: ControlPlaneStage;
  readonly note?: string | null;
}

export interface ControlPlaneAssignmentRequest {
  readonly expectedVersion: number;
  readonly assignedOperatorId?: string | null;
  readonly note?: string | null;
}

export interface ControlPlaneExpectedVersionRequest {
  readonly expectedVersion: number;
}

export interface InquiryListParams {
  readonly search?: string | undefined;
  readonly requestType?: string | undefined;
  readonly stage?: string | undefined;
  readonly assignedOperatorId?: string | undefined;
  readonly page?: number | undefined;
  readonly pageSize?: number | undefined;
}

export interface CustomerListParams {
  readonly search?: string | undefined;
  readonly stage?: string | undefined;
  readonly status?: string | undefined;
  readonly assignedOperatorId?: string | undefined;
  readonly page?: number | undefined;
  readonly pageSize?: number | undefined;
}

function buildQuery(params: Record<string, string | number | undefined | null>): string {
  const qs = new URLSearchParams();
  for (const [key, value] of Object.entries(params)) {
    if (value !== undefined && value !== null && String(value).trim() !== "") {
      qs.set(key, String(value).trim());
    }
  }
  const encoded = qs.toString();
  return encoded ? `?${encoded}` : "";
}

export function extractControlPlaneErrorCode(error: unknown): string | undefined {
  if (error instanceof ApiError) {
    return error.problemDetails?.code ?? undefined;
  }
  return undefined;
}

export type ControlPlaneErrorKey =
  | "controlPlane:errors.mfaStepUpRequired"
  | "controlPlane:errors.planCodeExists"
  | "controlPlane:errors.idempotencyConflict"
  | "controlPlane:errors.subscriptionAlreadyCurrent"
  | "controlPlane:errors.subscriptionRenewalConflict"
  | "controlPlane:errors.installmentScheduleExists"
  | "controlPlane:errors.installmentAllocationConflict"
  | "controlPlane:errors.provisioningBusinessConflict"
  | "controlPlane:errors.versionConflict"
  | "controlPlane:errors.forbidden"
  | "controlPlane:errors.contactRequired"
  | "controlPlane:errors.contactConflict"
  | "controlPlane:errors.emailInvalid"
  | "controlPlane:errors.phoneInvalid"
  | "controlPlane:errors.operatorNotFound"
  | "controlPlane:errors.notProspect"
  | "controlPlane:errors.notFormerCustomer"
  | "controlPlane:errors.activityInvalid"
  | "controlPlane:errors.planRequestInvalid"
  | "controlPlane:errors.planDependencyMissing"
  | "controlPlane:errors.limitNotSupported"
  | "controlPlane:errors.planModuleInvalid"
  | "controlPlane:errors.contractRequestInvalid"
  | "controlPlane:errors.subscriptionRequestInvalid"
  | "controlPlane:errors.installmentSumMismatch"
  | "controlPlane:errors.installmentScheduleInvalid"
  | "controlPlane:errors.receiptInvalid"
  | "controlPlane:errors.reminderPolicyInvalid"
  | "controlPlane:errors.provisioningRequestInvalid"
  | "controlPlane:errors.provisioningRecoveryUnavailable"
  | "controlPlane:errors.customerProvisioningExists"
  | "controlPlane:errors.supportApprovalConflict"
  | "controlPlane:errors.operatorRequestInvalid"
  | "controlPlane:errors.lastOperatorAdminProtected"
  | "controlPlane:errors.exportStorageUnavailable"
  | "controlPlane:errors.exportRequestInvalid"
  | "controlPlane:errors.generic";

export function getControlPlaneErrorMessageKey(error: unknown): ControlPlaneErrorKey {
  if (error instanceof ApiError) {
    const code = error.problemDetails?.code;
    if (code === "auth.mfa_step_up_required") {
      return "controlPlane:errors.mfaStepUpRequired";
    }
    if (code === "control_plane.plan_code_exists") {
      return "controlPlane:errors.planCodeExists";
    }
    if (code === "control_plane.idempotency_conflict") {
      return "controlPlane:errors.idempotencyConflict";
    }
    if (code === "control_plane.subscription_already_current") {
      return "controlPlane:errors.subscriptionAlreadyCurrent";
    }
    if (code === "control_plane.subscription_renewal_conflict") {
      return "controlPlane:errors.subscriptionRenewalConflict";
    }
    if (code === "control_plane.installment_schedule_exists") {
      return "controlPlane:errors.installmentScheduleExists";
    }
    if (code === "control_plane.installment_allocation_conflict") {
      return "controlPlane:errors.installmentAllocationConflict";
    }
    if (code === "control_plane.provisioning_business_conflict") {
      return "controlPlane:errors.provisioningBusinessConflict";
    }
    if (code === "control_plane.customer_provisioning_exists") {
      return "controlPlane:errors.customerProvisioningExists";
    }
    if (code === "control_plane.support_approval_conflict") {
      return "controlPlane:errors.supportApprovalConflict";
    }
    if (code === "control_plane.operator_request_invalid") {
      return "controlPlane:errors.operatorRequestInvalid";
    }
    if (code === "control_plane.last_operator_admin_protected") {
      return "controlPlane:errors.lastOperatorAdminProtected";
    }
    if (code === "export.file_storage_unavailable") {
      return "controlPlane:errors.exportStorageUnavailable";
    }
    if (
      code === "platform.tenant_export_request_invalid" ||
      code === "platform.tenant_export_idempotency_conflict"
    ) {
      return "controlPlane:errors.exportRequestInvalid";
    }
    if (
      code === "control_plane.customer_version_conflict" ||
      code === "control_plane.plan_version_conflict" ||
      code === "control_plane.trial_settings_version_conflict" ||
      code === "control_plane.trial_conversion_conflict" ||
      code === "control_plane.subscription_version_conflict" ||
      code === "control_plane.receipt_version_conflict" ||
      code === "control_plane.reminder_policy_version_conflict" ||
      code === "control_plane.access_restriction_version_conflict" ||
      code === "control_plane.operator_version_conflict" ||
      error.status === 409
    ) {
      return "controlPlane:errors.versionConflict";
    }
    if (error.status === 403) {
      return "controlPlane:errors.forbidden";
    }
    switch (code) {
      case "control_plane.customer_contact_required":
        return "controlPlane:errors.contactRequired";
      case "control_plane.customer_contact_conflict":
        return "controlPlane:errors.contactConflict";
      case "public.inquiry.email_invalid":
        return "controlPlane:errors.emailInvalid";
      case "public.inquiry.phone_invalid":
        return "controlPlane:errors.phoneInvalid";
      case "control_plane.operator_not_found":
        return "controlPlane:errors.operatorNotFound";
      case "control_plane.customer_not_prospect":
        return "controlPlane:errors.notProspect";
      case "control_plane.customer_not_former":
        return "controlPlane:errors.notFormerCustomer";
      case "control_plane.activity_invalid":
        return "controlPlane:errors.activityInvalid";
      case "control_plane.plan_request_invalid":
      case "control_plane.grants_invalid":
      case "control_plane.plan_grants_required":
        return "controlPlane:errors.planRequestInvalid";
      case "control_plane.plan_dependency_missing":
        return "controlPlane:errors.planDependencyMissing";
      case "control_plane.limit_not_supported":
        return "controlPlane:errors.limitNotSupported";
      case "control_plane.plan_module_unknown":
      case "control_plane.plan_module_not_purchasable":
        return "controlPlane:errors.planModuleInvalid";
      case "control_plane.contract_request_invalid":
      case "control_plane.trial_extension_invalid":
      case "control_plane.trial_settings_invalid":
        return "controlPlane:errors.contractRequestInvalid";
      case "control_plane.subscription_request_invalid":
      case "control_plane.subscription_transition_invalid":
        return "controlPlane:errors.subscriptionRequestInvalid";
      case "control_plane.installment_sum_must_match_agreement":
      case "control_plane.installment_amendment_total_invalid":
        return "controlPlane:errors.installmentSumMismatch";
      case "control_plane.installment_schedule_invalid":
      case "control_plane.installment_amendment_invalid":
      case "control_plane.installment_due_order_invalid":
      case "control_plane.installment_amendment_shape_invalid":
        return "controlPlane:errors.installmentScheduleInvalid";
      case "control_plane.receipt_currency_or_status_invalid":
      case "control_plane.receipt_invalid":
      case "control_plane.receipt_correction_invalid":
        return "controlPlane:errors.receiptInvalid";
      case "control_plane.reminder_policy_invalid":
      case "control_plane.reminder_recipient_invalid":
        return "controlPlane:errors.reminderPolicyInvalid";
      case "control_plane.provisioning_request_invalid":
      case "control_plane.timezone_invalid":
      case "control_plane.locale_invalid":
      case "control_plane.administrator_email_invalid":
        return "controlPlane:errors.provisioningRequestInvalid";
      case "control_plane.provisioning_not_recoverable":
      case "control_plane.provisioning_not_ready":
      case "control_plane.administrator_reset_failed":
        return "controlPlane:errors.provisioningRecoveryUnavailable";
      default:
        break;
    }
  }
  return "controlPlane:errors.generic";
}

export const controlPlaneApi = {
  getSession(signal?: AbortSignal): Promise<ControlPlaneSession> {
    return httpClient<ControlPlaneSession>("/api/v1/admin/session", signal ? { signal } : {});
  },

  getDashboard(signal?: AbortSignal): Promise<ControlPlaneDashboardSnapshot> {
    return httpClient<ControlPlaneDashboardSnapshot>("/api/v1/admin/dashboard", signal ? { signal } : {});
  },

  listAlerts(page = 1, pageSize = 20, signal?: AbortSignal): Promise<ControlPlaneOperatorAlertPage> {
    return httpClient<ControlPlaneOperatorAlertPage>(
      `/api/v1/admin/alerts${buildQuery({ page, pageSize })}`,
      signal ? { signal } : {}
    );
  },

  markAlertRead(alertId: string): Promise<void> {
    return httpClient<void>(`/api/v1/admin/alerts/${encodeURIComponent(alertId)}/read`, {
      method: "POST"
    });
  },

  listInquiries(params: InquiryListParams, signal?: AbortSignal): Promise<ControlPlaneInquiryPage> {
    return httpClient<ControlPlaneInquiryPage>(
      `/api/v1/admin/inquiries${buildQuery({
        search: params.search,
        requestType: params.requestType,
        stage: params.stage,
        assignedOperatorId: params.assignedOperatorId,
        page: params.page ?? 1,
        pageSize: params.pageSize ?? 20
      })}`,
      signal ? { signal } : {}
    );
  },

  listCustomers(params: CustomerListParams, signal?: AbortSignal): Promise<ControlPlaneCustomerPage> {
    return httpClient<ControlPlaneCustomerPage>(
      `/api/v1/admin/customers${buildQuery({
        search: params.search,
        stage: params.stage,
        status: params.status,
        assignedOperatorId: params.assignedOperatorId,
        page: params.page ?? 1,
        pageSize: params.pageSize ?? 20
      })}`,
      signal ? { signal } : {}
    );
  },

  getCustomerProfile(customerId: string, signal?: AbortSignal): Promise<ControlPlaneCustomerProfile> {
    return httpClient<ControlPlaneCustomerProfile>(
      `/api/v1/admin/customers/${encodeURIComponent(customerId)}`,
      signal ? { signal } : {}
    );
  },

  createCustomer(request: CreateControlPlaneCustomerRequest): Promise<ControlPlaneCustomerSummary> {
    return httpClient<ControlPlaneCustomerSummary>("/api/v1/admin/customers", {
      method: "POST",
      body: JSON.stringify(request)
    });
  },

  addActivity(customerId: string, request: ControlPlaneActivityRequest): Promise<ControlPlaneCustomerSummary> {
    return httpClient<ControlPlaneCustomerSummary>(
      `/api/v1/admin/customers/${encodeURIComponent(customerId)}/activities`,
      {
        method: "POST",
        body: JSON.stringify(request)
      }
    );
  },

  assignCustomer(customerId: string, request: ControlPlaneAssignmentRequest): Promise<ControlPlaneCustomerSummary> {
    return httpClient<ControlPlaneCustomerSummary>(
      `/api/v1/admin/customers/${encodeURIComponent(customerId)}/assignment`,
      {
        method: "PUT",
        body: JSON.stringify(request)
      }
    );
  },

  changeCustomerStage(customerId: string, request: ControlPlaneStageRequest): Promise<ControlPlaneCustomerSummary> {
    return httpClient<ControlPlaneCustomerSummary>(
      `/api/v1/admin/customers/${encodeURIComponent(customerId)}/stage`,
      {
        method: "PUT",
        body: JSON.stringify(request)
      }
    );
  },

  convertCustomer(customerId: string, request: ControlPlaneExpectedVersionRequest): Promise<ControlPlaneCustomerSummary> {
    return httpClient<ControlPlaneCustomerSummary>(
      `/api/v1/admin/customers/${encodeURIComponent(customerId)}/convert`,
      {
        method: "POST",
        body: JSON.stringify(request)
      }
    );
  },

  reactivateCustomer(customerId: string, request: ControlPlaneExpectedVersionRequest): Promise<ControlPlaneCustomerSummary> {
    return httpClient<ControlPlaneCustomerSummary>(
      `/api/v1/admin/customers/${encodeURIComponent(customerId)}/reactivate`,
      {
        method: "POST",
        body: JSON.stringify(request)
      }
    );
  },

  listOperatorAssignees(search?: string, page = 1, pageSize = 25, signal?: AbortSignal): Promise<ControlPlaneOperatorAssigneePage> {
    return httpClient<ControlPlaneOperatorAssigneePage>(
      `/api/v1/admin/operators/assignees${buildQuery({ search, page, pageSize })}`,
      signal ? { signal } : {}
    );
  },

  getOperatorDisplay(identityId: string, signal?: AbortSignal): Promise<ControlPlaneOperatorAssignee> {
    return httpClient<ControlPlaneOperatorAssignee>(
      `/api/v1/admin/operators/${encodeURIComponent(identityId)}/display`,
      signal ? { signal } : {}
    );
  },

  listOperators(
    paramsOrPage: number | OperatorListParams = 1,
    pageSize = 100,
    signal?: AbortSignal
  ): Promise<ControlPlaneOperatorPage> {
    const query =
      typeof paramsOrPage === "number"
        ? { status: "Active", page: paramsOrPage, pageSize }
        : {
            search: paramsOrPage.search,
            status: paramsOrPage.status,
            page: paramsOrPage.page ?? 1,
            pageSize: paramsOrPage.pageSize ?? 20
          };
    return httpClient<ControlPlaneOperatorPage>(
      `/api/v1/admin/operators${buildQuery(query)}`,
      signal ? { signal } : {}
    );
  },

  listOperatorCandidates(search: string, page: number, signal?: AbortSignal): Promise<ControlPlaneOperatorCandidatePage> {
    return httpClient<ControlPlaneOperatorCandidatePage>(
      `/api/v1/admin/operators/identity-candidates${buildQuery({ search, page, pageSize: 20 })}`,
      signal ? { signal } : {}
    );
  },

  listOperatorHistory(targetIdentityId: string | undefined, page: number, pageSize: number, signal?: AbortSignal): Promise<ControlPlaneOperatorHistoryPage> {
    return httpClient<ControlPlaneOperatorHistoryPage>(
      `/api/v1/admin/operators/history${buildQuery({ targetIdentityId, page, pageSize })}`,
      signal ? { signal } : {}
    );
  },

  updateOperatorPermissions(
    identityId: string,
    request: UpdateControlPlaneOperatorPermissionsRequest
  ): Promise<UpdateControlPlaneOperatorPermissionsResponse> {
    return httpClient<UpdateControlPlaneOperatorPermissionsResponse>(
      `/api/v1/admin/operators/${encodeURIComponent(identityId)}/permissions`,
      {
        method: "PUT",
        body: JSON.stringify(request)
      }
    );
  },

  createOperator(request: CreateControlPlaneOperatorRequest): Promise<CreatedControlPlaneOperator> {
    return httpClient<CreatedControlPlaneOperator>("/api/v1/admin/operators", {
      method: "POST",
      body: JSON.stringify(request)
    });
  },

  getExpiryJobStatus(signal?: AbortSignal): Promise<ControlPlaneJobStatus | null> {
    return httpClient<ControlPlaneJobStatus | null>(
      "/api/v1/admin/operations/jobs/control-plane-expiry",
      signal ? { signal } : {}
    );
  },

  listModuleCatalog(signal?: AbortSignal): Promise<readonly ModuleRegistryItem[]> {
    return httpClient<readonly ModuleRegistryItem[]>("/api/v1/modules", signal ? { signal } : {});
  },

  listPlans(params?: PlanListParams, signal?: AbortSignal): Promise<readonly ControlPlanePlan[]> {
    return httpClient<readonly ControlPlanePlan[]>(
      `/api/v1/admin/plans${buildQuery({
        active: params?.active === undefined ? undefined : String(params.active),
        visibility: params?.visibility,
        publishedOnly: params?.publishedOnly === undefined ? undefined : String(params.publishedOnly),
        search: params?.search,
        page: params?.page ?? 1,
        pageSize: params?.pageSize ?? 50
      })}`,
      signal ? { signal } : {}
    );
  },

  getPlan(planId: string, signal?: AbortSignal): Promise<ControlPlanePlan> {
    return httpClient<ControlPlanePlan>(
      `/api/v1/admin/plans/${encodeURIComponent(planId)}`,
      signal ? { signal } : {}
    );
  },

  getPlanVersion(planId: string, version: number, signal?: AbortSignal): Promise<ControlPlanePlanVersion> {
    return httpClient<ControlPlanePlanVersion>(
      `/api/v1/admin/plans/${encodeURIComponent(planId)}/versions/${encodeURIComponent(String(version))}`,
      signal ? { signal } : {}
    );
  },

  createPlan(request: SaveControlPlanePlanRequest): Promise<ControlPlanePlan> {
    return httpClient<ControlPlanePlan>("/api/v1/admin/plans", {
      method: "POST",
      body: JSON.stringify(request)
    });
  },

  updatePlan(planId: string, request: SaveControlPlanePlanRequest): Promise<ControlPlanePlan> {
    return httpClient<ControlPlanePlan>(`/api/v1/admin/plans/${encodeURIComponent(planId)}`, {
      method: "PUT",
      body: JSON.stringify(request)
    });
  },

  publishPlan(planId: string, expectedVersion: number): Promise<ControlPlanePlanVersion> {
    return httpClient<ControlPlanePlanVersion>(`/api/v1/admin/plans/${encodeURIComponent(planId)}/publish`, {
      method: "POST",
      body: JSON.stringify({ expectedVersion })
    });
  },

  createProvisioning(
    request: ControlPlaneProvisioningRequest,
    idempotencyKey: string
  ): Promise<ControlPlaneProvisioningOperation> {
    return httpClient<ControlPlaneProvisioningOperation>("/api/v1/admin/provisioning", {
      method: "POST",
      headers: { "Idempotency-Key": idempotencyKey },
      body: JSON.stringify(request)
    });
  },

  getProvisioning(operationId: string, signal?: AbortSignal): Promise<ControlPlaneProvisioningOperation> {
    return httpClient<ControlPlaneProvisioningOperation>(
      `/api/v1/admin/provisioning/${encodeURIComponent(operationId)}`,
      signal ? { signal } : {}
    );
  },

  retryProvisioning(operationId: string): Promise<ControlPlaneProvisioningOperation> {
    return httpClient<ControlPlaneProvisioningOperation>(
      `/api/v1/admin/provisioning/${encodeURIComponent(operationId)}/retry`,
      { method: "POST" }
    );
  },

  resetProvisioningAdminCredential(operationId: string): Promise<{ readonly temporaryPassword: string }> {
    return httpClient<{ readonly temporaryPassword: string }>(
      `/api/v1/admin/provisioning/${encodeURIComponent(operationId)}/administrator/credential-reset`,
      { method: "POST" }
    );
  },

  listTrials(params: TrialListParams, signal?: AbortSignal): Promise<readonly ControlPlaneTrial[]> {
    return httpClient<readonly ControlPlaneTrial[]>(
      `/api/v1/admin/trials${buildQuery({
        status: params.status,
        customerId: params.customerId,
        page: params.page ?? 1,
        pageSize: params.pageSize ?? 20
      })}`,
      signal ? { signal } : {}
    );
  },

  getTrialSettings(signal?: AbortSignal): Promise<ControlPlaneTrialSettings | null> {
    return httpClient<ControlPlaneTrialSettings | null>(
      "/api/v1/admin/trial-settings",
      signal ? { signal } : {}
    );
  },

  updateTrialSettings(request: SetControlPlaneTrialSettingsRequest): Promise<ControlPlaneTrialSettings> {
    return httpClient<ControlPlaneTrialSettings>("/api/v1/admin/trial-settings", {
      method: "PUT",
      body: JSON.stringify(request)
    });
  },

  issueTrial(request: IssueControlPlaneTrialRequest): Promise<ControlPlaneTrial> {
    return httpClient<ControlPlaneTrial>("/api/v1/admin/trials", {
      method: "POST",
      body: JSON.stringify(request)
    });
  },

  extendTrial(trialId: string, request: ExtendControlPlaneTrialRequest): Promise<ControlPlaneTrial> {
    return httpClient<ControlPlaneTrial>(`/api/v1/admin/trials/${encodeURIComponent(trialId)}/extend`, {
      method: "POST",
      body: JSON.stringify(request)
    });
  },

  endTrial(trialId: string, request: EndControlPlaneTrialRequest): Promise<ControlPlaneTrial> {
    return httpClient<ControlPlaneTrial>(`/api/v1/admin/trials/${encodeURIComponent(trialId)}/end`, {
      method: "POST",
      body: JSON.stringify(request)
    });
  },

  convertTrial(trialId: string, request: ConvertControlPlaneTrialRequest): Promise<ControlPlaneSubscription> {
    return httpClient<ControlPlaneSubscription>(`/api/v1/admin/trials/${encodeURIComponent(trialId)}/convert`, {
      method: "POST",
      body: JSON.stringify(request)
    });
  },

  listSubscriptions(params: SubscriptionListParams, signal?: AbortSignal): Promise<readonly ControlPlaneSubscription[]> {
    return httpClient<readonly ControlPlaneSubscription[]>(
      `/api/v1/admin/subscriptions${buildQuery({
        status: params.status,
        customerId: params.customerId,
        page: params.page ?? 1,
        pageSize: params.pageSize ?? 20
      })}`,
      signal ? { signal } : {}
    );
  },

  getSubscription(subscriptionId: string, signal?: AbortSignal): Promise<ControlPlaneSubscription> {
    return httpClient<ControlPlaneSubscription>(
      `/api/v1/admin/subscriptions/${encodeURIComponent(subscriptionId)}`,
      signal ? { signal } : {}
    );
  },

  issueSubscription(request: IssueControlPlaneSubscriptionRequest): Promise<ControlPlaneSubscription> {
    return httpClient<ControlPlaneSubscription>("/api/v1/admin/subscriptions", {
      method: "POST",
      body: JSON.stringify(request)
    });
  },

  suspendSubscription(subscriptionId: string, request: TransitionControlPlaneSubscriptionRequest): Promise<ControlPlaneSubscription> {
    return httpClient<ControlPlaneSubscription>(
      `/api/v1/admin/subscriptions/${encodeURIComponent(subscriptionId)}/suspend`,
      { method: "POST", body: JSON.stringify(request) }
    );
  },

  reinstateSubscription(subscriptionId: string, request: TransitionControlPlaneSubscriptionRequest): Promise<ControlPlaneSubscription> {
    return httpClient<ControlPlaneSubscription>(
      `/api/v1/admin/subscriptions/${encodeURIComponent(subscriptionId)}/reinstate`,
      { method: "POST", body: JSON.stringify(request) }
    );
  },

  endSubscription(subscriptionId: string, request: TransitionControlPlaneSubscriptionRequest): Promise<ControlPlaneSubscription> {
    return httpClient<ControlPlaneSubscription>(
      `/api/v1/admin/subscriptions/${encodeURIComponent(subscriptionId)}/end`,
      { method: "POST", body: JSON.stringify(request) }
    );
  },

  renewSubscription(subscriptionId: string, request: RenewControlPlaneSubscriptionRequest): Promise<ControlPlaneSubscription> {
    return httpClient<ControlPlaneSubscription>(
      `/api/v1/admin/subscriptions/${encodeURIComponent(subscriptionId)}/renewals`,
      { method: "POST", body: JSON.stringify(request) }
    );
  },

  amendSubscription(subscriptionId: string, request: AmendControlPlaneSubscriptionRequest): Promise<ControlPlaneSubscription> {
    return httpClient<ControlPlaneSubscription>(
      `/api/v1/admin/subscriptions/${encodeURIComponent(subscriptionId)}/amendments`,
      { method: "POST", body: JSON.stringify(request) }
    );
  },

  listCollections(params: CollectionListParams, signal?: AbortSignal): Promise<readonly ControlPlaneCollectionSummary[]> {
    return httpClient<readonly ControlPlaneCollectionSummary[]>(
      `/api/v1/admin/collections${buildQuery({
        status: params.status,
        dueBefore: params.dueBefore,
        currencyCode: params.currencyCode,
        page: params.page ?? 1,
        pageSize: params.pageSize ?? 20
      })}`,
      signal ? { signal } : {}
    );
  },

  getSubscriptionCollections(subscriptionId: string, signal?: AbortSignal): Promise<ControlPlaneCollectionDetail> {
    return httpClient<ControlPlaneCollectionDetail>(
      `/api/v1/admin/subscriptions/${encodeURIComponent(subscriptionId)}/collections`,
      signal ? { signal } : {}
    );
  },

  createInstallments(
    subscriptionId: string,
    installments: readonly CollectionInstallmentRequest[]
  ): Promise<readonly CollectionInstallment[]> {
    return httpClient<readonly CollectionInstallment[]>(
      `/api/v1/admin/subscriptions/${encodeURIComponent(subscriptionId)}/installments`,
      { method: "POST", body: JSON.stringify({ installments }) }
    );
  },

  amendInstallments(
    subscriptionId: string,
    request: AmendCollectionScheduleRequest
  ): Promise<readonly CollectionInstallment[]> {
    return httpClient<readonly CollectionInstallment[]>(
      `/api/v1/admin/subscriptions/${encodeURIComponent(subscriptionId)}/installments`,
      { method: "PUT", body: JSON.stringify(request) }
    );
  },

  recordReceipt(
    subscriptionId: string,
    request: RecordCollectionReceiptRequest
  ): Promise<CollectionReceipt> {
    return httpClient<CollectionReceipt>(
      `/api/v1/admin/subscriptions/${encodeURIComponent(subscriptionId)}/receipts`,
      { method: "POST", body: JSON.stringify(request) }
    );
  },

  reverseReceipt(receiptId: string, request: ControlPlaneReceiptReversalRequest): Promise<void> {
    return httpClient<void>(`/api/v1/admin/receipts/${encodeURIComponent(receiptId)}/reversals`, {
      method: "POST",
      body: JSON.stringify(request)
    });
  },

  getReminderPolicy(signal?: AbortSignal): Promise<ControlPlaneReminderPolicy> {
    return httpClient<ControlPlaneReminderPolicy>(
      "/api/v1/admin/collections/reminder-policy",
      signal ? { signal } : {}
    );
  },

  updateReminderPolicy(request: SetControlPlaneReminderPolicyRequest): Promise<ControlPlaneReminderPolicy> {
    return httpClient<ControlPlaneReminderPolicy>("/api/v1/admin/collections/reminder-policy", {
      method: "PUT",
      body: JSON.stringify(request)
    });
  },

  getTenantAccessRestriction(
    tenantId: string,
    signal?: AbortSignal
  ): Promise<ControlPlaneAccessRestriction | null> {
    return httpClient<ControlPlaneAccessRestriction | null>(
      `/api/v1/admin/tenants/${encodeURIComponent(tenantId)}/access-restriction`,
      signal ? { signal } : {}
    );
  },

  setTenantAccessRestriction(
    tenantId: string,
    request: SetControlPlaneAccessRestrictionRequest
  ): Promise<ControlPlaneAccessRestrictionResult> {
    return httpClient<ControlPlaneAccessRestrictionResult>(
      `/api/v1/admin/tenants/${encodeURIComponent(tenantId)}/access-restriction`,
      {
        method: "PUT",
        body: JSON.stringify(request)
      }
    );
  },

  offboardCustomer(
    customerId: string,
    request: ControlPlaneCustomerOffboardingRequest
  ): Promise<unknown> {
    return httpClient<unknown>(
      `/api/v1/admin/customers/${encodeURIComponent(customerId)}/offboarding`,
      {
        method: "POST",
        body: JSON.stringify(request)
      }
    );
  },

  getTenantSetupReadiness(
    tenantId: string,
    signal?: AbortSignal
  ): Promise<TenantSetupReadinessResponse> {
    return httpClient<TenantSetupReadinessResponse>(
      `/api/v1/admin/tenants/${encodeURIComponent(tenantId)}/setup-readiness`,
      signal ? { signal } : {}
    );
  },

  listTenantSupportAccess(
    tenantId: string,
    page = 1,
    pageSize = 20,
    signal?: AbortSignal
  ): Promise<ControlPlaneSupportAccessListResponse> {
    return httpClient<ControlPlaneSupportAccessListResponse>(
      `/api/v1/admin/tenants/${encodeURIComponent(tenantId)}/support-access${buildQuery({ page, pageSize })}`,
      signal ? { signal } : {}
    );
  },

  requestTenantSupportAccess(
    tenantId: string,
    request: ControlPlaneSupportAccessRequest
  ): Promise<ControlPlaneSupportAccessMutationResponse> {
    return httpClient<ControlPlaneSupportAccessMutationResponse>(
      `/api/v1/admin/tenants/${encodeURIComponent(tenantId)}/support-access`,
      {
        method: "POST",
        body: JSON.stringify(request)
      }
    );
  },

  approveTenantSupportAccess(
    tenantId: string,
    grantId: string
  ): Promise<ControlPlaneSupportAccessMutationResponse> {
    return httpClient<ControlPlaneSupportAccessMutationResponse>(
      `/api/v1/admin/tenants/${encodeURIComponent(tenantId)}/support-access/${encodeURIComponent(grantId)}/approve`,
      { method: "POST" }
    );
  },

  revokeTenantSupportAccess(tenantId: string, grantId: string): Promise<void> {
    return httpClient<void>(
      `/api/v1/admin/tenants/${encodeURIComponent(tenantId)}/support-access/${encodeURIComponent(grantId)}/revoke`,
      { method: "POST" }
    );
  },

  listCustomerSupportCases(
    customerId: string,
    grantId: string,
    page = 1,
    pageSize = 20,
    signal?: AbortSignal
  ): Promise<ControlPlaneSupportCasePage> {
    return httpClient<ControlPlaneSupportCasePage>(
      `/api/v1/admin/customers/${encodeURIComponent(customerId)}/support-cases${buildQuery({ grantId, page, pageSize })}`,
      signal ? { signal } : {}
    );
  },

  listTenantSupportCases(
    tenantId: string,
    grantId: string,
    page = 1,
    pageSize = 20,
    signal?: AbortSignal
  ): Promise<ControlPlaneSupportCasePage> {
    return httpClient<ControlPlaneSupportCasePage>(
      `/api/v1/admin/tenants/${encodeURIComponent(tenantId)}/support-cases${buildQuery({ grantId, page, pageSize })}`,
      signal ? { signal } : {}
    );
  },

  getTenantSupportCase(
    tenantId: string,
    caseId: string,
    grantId: string,
    signal?: AbortSignal
  ): Promise<ControlPlaneSupportCaseDetails> {
    return httpClient<ControlPlaneSupportCaseDetails>(
      `/api/v1/admin/tenants/${encodeURIComponent(tenantId)}/support-cases/${encodeURIComponent(caseId)}${buildQuery({ grantId })}`,
      signal ? { signal } : {}
    );
  },

  getTenantCommercialSubscription(signal?: AbortSignal): Promise<ControlPlaneTenantCommercialSummary> {
    return httpClient<ControlPlaneTenantCommercialSummary>(
      "/api/v1/platform/tenant-commercial/subscription",
      signal ? { signal } : {}
    );
  },

  getTenantCommercialContact(signal?: AbortSignal): Promise<ControlPlaneCustomerSummary> {
    return httpClient<ControlPlaneCustomerSummary>(
      "/api/v1/platform/tenant-commercial/contact",
      signal ? { signal } : {}
    );
  },

  updateTenantCommercialContact(
    request: UpdateControlPlaneTenantContactRequest
  ): Promise<ControlPlaneCustomerSummary> {
    return httpClient<ControlPlaneCustomerSummary>(
      "/api/v1/platform/tenant-commercial/contact",
      {
        method: "PUT",
        body: JSON.stringify(request)
      }
    );
  },

  listTenantExports(
    tenantId: string,
    limit = 10,
    signal?: AbortSignal
  ): Promise<readonly TenantDataExportJob[]> {
    return httpClient<readonly TenantDataExportJob[]>(
      `/api/v1/platform/tenant-commercial/${encodeURIComponent(tenantId)}/exports?limit=${encodeURIComponent(String(limit))}`,
      signal ? { signal } : {}
    );
  },

  requestTenantExport(tenantId: string, idempotencyKey: string): Promise<TenantDataExportJob> {
    return httpClient<TenantDataExportJob>(
      `/api/v1/platform/tenant-commercial/${encodeURIComponent(tenantId)}/exports`,
      {
        method: "POST",
        headers: { "Idempotency-Key": idempotencyKey }
      }
    );
  },

  retryTenantExport(tenantId: string, exportId: string): Promise<TenantDataExportJob> {
    return httpClient<TenantDataExportJob>(
      `/api/v1/platform/tenant-commercial/${encodeURIComponent(tenantId)}/exports/${encodeURIComponent(exportId)}/retry`,
      { method: "POST" }
    );
  },

  getTenantExport(
    tenantId: string,
    exportId: string,
    signal?: AbortSignal
  ): Promise<TenantDataExportJob> {
    return httpClient<TenantDataExportJob>(
      `/api/v1/platform/tenant-commercial/${encodeURIComponent(tenantId)}/exports/${encodeURIComponent(exportId)}`,
      signal ? { signal } : {}
    );
  },

  async downloadTenantExport(tenantId: string, exportId: string): Promise<{ readonly blob: Blob; readonly fileName: string }> {
    const response = await fetch(
      `/api/v1/platform/tenant-commercial/${encodeURIComponent(tenantId)}/exports/${encodeURIComponent(exportId)}/download`,
      {
        method: "GET",
        credentials: "include",
        headers: { "X-Correlation-Id": crypto.randomUUID() }
      }
    );
    if (!response.ok) {
      let problemDetails: { code?: string; detail?: string; title?: string } | undefined;
      try {
        problemDetails = (await response.json()) as { code?: string; detail?: string; title?: string };
      } catch {
        problemDetails = undefined;
      }
      throw new ApiError(response.status, response.statusText, problemDetails);
    }
    const blob = await response.blob();
    return {
      blob,
      fileName: `customer-export-${exportId.replace(/-/g, "")}.zip`
    };
  }
};
