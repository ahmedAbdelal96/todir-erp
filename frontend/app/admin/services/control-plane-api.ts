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
}

export interface ControlPlaneCustomerProfile {
  readonly customer: ControlPlaneCustomerSummary;
  readonly activities: readonly ControlPlaneCustomerActivity[];
  readonly inquiryCount: number;
  readonly trials: readonly ControlPlaneTrial[];
  readonly subscriptions: readonly ControlPlaneSubscription[];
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

export function getControlPlaneErrorMessageKey(error: unknown): string {
  if (error instanceof ApiError) {
    const code = error.problemDetails?.code;
    if (code === "control_plane.customer_version_conflict" || error.status === 409) {
      return "controlPlane:errors.versionConflict";
    }
    if (code === "auth.mfa_step_up_required") {
      return "controlPlane:errors.mfaStepUpRequired";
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
        pageSize: params.pageSize ?? 25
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
        pageSize: params.pageSize ?? 25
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

  listOperators(page = 1, pageSize = 100, signal?: AbortSignal): Promise<ControlPlaneOperatorPage> {
    return httpClient<ControlPlaneOperatorPage>(
      `/api/v1/admin/operators${buildQuery({ status: "Active", page, pageSize })}`,
      signal ? { signal } : {}
    );
  }
};
