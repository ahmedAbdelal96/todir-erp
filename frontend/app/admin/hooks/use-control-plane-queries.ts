import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { ApiError } from "../../../core/api/http-client.ts";
import {
  controlPlaneApi,
  type AmendCollectionScheduleRequest,
  type AmendControlPlaneSubscriptionRequest,
  type CollectionInstallmentRequest,
  type CollectionListParams,
  type ControlPlaneActivityRequest,
  type ControlPlaneAssignmentRequest,
  type ControlPlaneCustomerOffboardingRequest,
  type ControlPlaneExpectedVersionRequest,
  type ControlPlaneProvisioningRequest,
  type ControlPlaneReceiptReversalRequest,
  type ControlPlaneStageRequest,
  type ControlPlaneSupportAccessRequest,
  type ConvertControlPlaneTrialRequest,
  type CreateControlPlaneCustomerRequest,
  type CustomerListParams,
  type EndControlPlaneTrialRequest,
  type ExtendControlPlaneTrialRequest,
  type InquiryListParams,
  type IssueControlPlaneSubscriptionRequest,
  type IssueControlPlaneTrialRequest,
  type OperatorListParams,
  type PlanListParams,
  type RecordCollectionReceiptRequest,
  type RenewControlPlaneSubscriptionRequest,
  type SaveControlPlanePlanRequest,
  type SetControlPlaneAccessRestrictionRequest,
  type SetControlPlaneReminderPolicyRequest,
  type SetControlPlaneTrialSettingsRequest,
  type SubscriptionListParams,
  type TransitionControlPlaneSubscriptionRequest,
  type TrialListParams,
  type UpdateControlPlaneOperatorPermissionsRequest
} from "../services/control-plane-api.ts";

/**
 * Dedicated Control Plane query key factory completely isolated from tenant ERP query keys.
 */
export const controlPlaneKeys = {
  all: ["control-plane"] as const,
  session: () => ["control-plane", "session"] as const,
  scoped: (operatorId: string, permFingerprint: string) =>
    ["control-plane", operatorId, permFingerprint] as const,
  dashboard: (operatorId: string, permFingerprint: string) =>
    ["control-plane", operatorId, permFingerprint, "dashboard"] as const,
  alerts: (operatorId: string, permFingerprint: string, page: number, pageSize: number) =>
    ["control-plane", operatorId, permFingerprint, "alerts", page, pageSize] as const,
  inquiries: (operatorId: string, permFingerprint: string, params: InquiryListParams) =>
    ["control-plane", operatorId, permFingerprint, "inquiries", params] as const,
  customers: (operatorId: string, permFingerprint: string, params: CustomerListParams) =>
    ["control-plane", operatorId, permFingerprint, "customers", params] as const,
  customerProfile: (operatorId: string, permFingerprint: string, customerId: string) =>
    ["control-plane", operatorId, permFingerprint, "customer-profile", customerId] as const,
  operators: (operatorId: string, permFingerprint: string, params?: OperatorListParams) =>
    ["control-plane", operatorId, permFingerprint, "operators", params ?? {}] as const,
  operatorHistory: (operatorId: string, permFingerprint: string, targetIdentityId: string | undefined, page: number) =>
    ["control-plane", operatorId, permFingerprint, "operator-history", targetIdentityId ?? "", page] as const,
  assignees: (operatorId: string, permFingerprint: string, search?: string, page = 1) =>
    ["control-plane", operatorId, permFingerprint, "operator-assignees", search ?? "", page] as const,
  operatorDisplay: (operatorId: string, permFingerprint: string, identityId: string) =>
    ["control-plane", operatorId, permFingerprint, "operator-display", identityId] as const,
  expiryJob: (operatorId: string, permFingerprint: string) =>
    ["control-plane", operatorId, permFingerprint, "operations", "expiry-job"] as const,
  moduleCatalog: (operatorId: string, permFingerprint: string) =>
    ["control-plane", operatorId, permFingerprint, "module-catalog"] as const,
  plans: (operatorId: string, permFingerprint: string, params?: PlanListParams) =>
    ["control-plane", operatorId, permFingerprint, "plans", params ?? {}] as const,
  planVersion: (operatorId: string, permFingerprint: string, planId: string, version: number) =>
    ["control-plane", operatorId, permFingerprint, "plan-version", planId, version] as const,
  accessRestriction: (operatorId: string, permFingerprint: string, tenantId: string) =>
    ["control-plane", operatorId, permFingerprint, "access-restriction", tenantId] as const,
  setupReadiness: (operatorId: string, permFingerprint: string, tenantId: string) =>
    ["control-plane", operatorId, permFingerprint, "setup-readiness", tenantId] as const,
  supportAccess: (operatorId: string, permFingerprint: string, tenantId: string, page: number, pageSize: number) =>
    ["control-plane", operatorId, permFingerprint, "support-access", tenantId, page, pageSize] as const,
  supportCases: (operatorId: string, permFingerprint: string, tenantId: string, grantId: string, page: number, pageSize: number) =>
    ["control-plane", operatorId, permFingerprint, "support-cases", tenantId, grantId, page, pageSize] as const,
  supportCaseDetail: (operatorId: string, permFingerprint: string, tenantId: string, caseId: string, grantId: string) =>
    ["control-plane", operatorId, permFingerprint, "support-case-detail", tenantId, caseId, grantId] as const,
  trialSettings: (operatorId: string, permFingerprint: string) =>
    ["control-plane", operatorId, permFingerprint, "trial-settings"] as const,
  trials: (operatorId: string, permFingerprint: string, params: TrialListParams) =>
    ["control-plane", operatorId, permFingerprint, "trials", params] as const,
  subscriptions: (operatorId: string, permFingerprint: string, params: SubscriptionListParams) =>
    ["control-plane", operatorId, permFingerprint, "subscriptions", params] as const,
  collections: (operatorId: string, permFingerprint: string, params: CollectionListParams) =>
    ["control-plane", operatorId, permFingerprint, "collections", params] as const,
  subscriptionCollections: (operatorId: string, permFingerprint: string, subscriptionId: string) =>
    ["control-plane", operatorId, permFingerprint, "subscription-collections", subscriptionId] as const,
  reminderPolicy: (operatorId: string, permFingerprint: string) =>
    ["control-plane", operatorId, permFingerprint, "reminder-policy"] as const
};

function shouldRetryAdminRead(failureCount: number, error: unknown): boolean {
  if (
    error instanceof ApiError &&
    (error.status === 400 || error.status === 401 || error.status === 403 || error.status === 404)
  ) {
    return false;
  }
  return failureCount < 1;
}

export function useControlPlaneDashboard(
  operatorId: string,
  permFingerprint: string,
  enabled: boolean
) {
  return useQuery({
    queryKey: controlPlaneKeys.dashboard(operatorId, permFingerprint),
    queryFn: ({ signal }) => controlPlaneApi.getDashboard(signal),
    enabled: Boolean(operatorId && enabled),
    staleTime: 30_000,
    retry: shouldRetryAdminRead
  });
}

export function useControlPlaneAlerts(
  operatorId: string,
  permFingerprint: string,
  page = 1,
  pageSize = 20,
  enabled = true
) {
  return useQuery({
    queryKey: controlPlaneKeys.alerts(operatorId, permFingerprint, page, pageSize),
    queryFn: ({ signal }) => controlPlaneApi.listAlerts(page, pageSize, signal),
    enabled: Boolean(operatorId && enabled),
    staleTime: 20_000,
    retry: shouldRetryAdminRead
  });
}

export function useMarkAlertReadMutation(operatorId: string, permFingerprint: string) {
  const queryClient = useQueryClient();
  return useMutation({
    mutationFn: (alertId: string) => controlPlaneApi.markAlertRead(alertId),
    onSuccess: () => {
      void queryClient.invalidateQueries({
        queryKey: ["control-plane", operatorId, permFingerprint, "alerts"]
      });
    }
  });
}

export function useControlPlaneInquiries(
  operatorId: string,
  permFingerprint: string,
  params: InquiryListParams,
  enabled: boolean
) {
  return useQuery({
    queryKey: controlPlaneKeys.inquiries(operatorId, permFingerprint, params),
    queryFn: ({ signal }) => controlPlaneApi.listInquiries(params, signal),
    enabled: Boolean(operatorId && enabled),
    staleTime: 15_000,
    retry: shouldRetryAdminRead
  });
}

export function useControlPlaneCustomers(
  operatorId: string,
  permFingerprint: string,
  params: CustomerListParams,
  enabled: boolean
) {
  return useQuery({
    queryKey: controlPlaneKeys.customers(operatorId, permFingerprint, params),
    queryFn: ({ signal }) => controlPlaneApi.listCustomers(params, signal),
    enabled: Boolean(operatorId && enabled),
    staleTime: 15_000,
    retry: shouldRetryAdminRead
  });
}

export function useControlPlaneCustomerProfile(
  operatorId: string,
  permFingerprint: string,
  customerId: string | undefined,
  enabled: boolean
) {
  return useQuery({
    queryKey: controlPlaneKeys.customerProfile(operatorId, permFingerprint, customerId ?? ""),
    queryFn: ({ signal }) => controlPlaneApi.getCustomerProfile(customerId ?? "", signal),
    enabled: Boolean(operatorId && customerId && enabled),
    staleTime: 15_000,
    retry: shouldRetryAdminRead
  });
}

export function useControlPlaneOperators(
  operatorId: string,
  permFingerprint: string,
  enabled: boolean
) {
  return useQuery({
    queryKey: controlPlaneKeys.operators(operatorId, permFingerprint),
    queryFn: ({ signal }) => controlPlaneApi.listOperators(1, 100, signal),
    enabled: Boolean(operatorId && enabled),
    staleTime: 60_000,
    retry: shouldRetryAdminRead
  });
}

export function useCreateCustomerMutation(operatorId: string, permFingerprint: string) {
  const queryClient = useQueryClient();
  return useMutation({
    mutationFn: (request: CreateControlPlaneCustomerRequest) => controlPlaneApi.createCustomer(request),
    onSuccess: () => {
      void queryClient.invalidateQueries({
        queryKey: ["control-plane", operatorId, permFingerprint, "customers"]
      });
      void queryClient.invalidateQueries({
        queryKey: controlPlaneKeys.dashboard(operatorId, permFingerprint)
      });
    }
  });
}

function invalidateCustomerRelatedQueries(
  queryClient: ReturnType<typeof useQueryClient>,
  operatorId: string,
  permFingerprint: string,
  customerId: string
) {
  void queryClient.invalidateQueries({
    queryKey: controlPlaneKeys.customerProfile(operatorId, permFingerprint, customerId)
  });
  void queryClient.invalidateQueries({
    queryKey: ["control-plane", operatorId, permFingerprint, "customers"]
  });
  void queryClient.invalidateQueries({
    queryKey: ["control-plane", operatorId, permFingerprint, "inquiries"]
  });
  void queryClient.invalidateQueries({
    queryKey: controlPlaneKeys.dashboard(operatorId, permFingerprint)
  });
}

export function useAddCustomerActivityMutation(
  operatorId: string,
  permFingerprint: string,
  customerId: string
) {
  const queryClient = useQueryClient();
  return useMutation({
    mutationFn: (request: ControlPlaneActivityRequest) =>
      controlPlaneApi.addActivity(customerId, request),
    onSuccess: () => invalidateCustomerRelatedQueries(queryClient, operatorId, permFingerprint, customerId),
    onError: (err) => {
      if (err instanceof ApiError && err.status === 409) {
        void queryClient.invalidateQueries({
          queryKey: controlPlaneKeys.customerProfile(operatorId, permFingerprint, customerId)
        });
      }
    }
  });
}

export function useAssignCustomerMutation(
  operatorId: string,
  permFingerprint: string,
  customerId: string
) {
  const queryClient = useQueryClient();
  return useMutation({
    mutationFn: (request: ControlPlaneAssignmentRequest) =>
      controlPlaneApi.assignCustomer(customerId, request),
    onSuccess: () => invalidateCustomerRelatedQueries(queryClient, operatorId, permFingerprint, customerId),
    onError: (err) => {
      if (err instanceof ApiError && err.status === 409) {
        void queryClient.invalidateQueries({
          queryKey: controlPlaneKeys.customerProfile(operatorId, permFingerprint, customerId)
        });
      }
    }
  });
}

export function useChangeCustomerStageMutation(
  operatorId: string,
  permFingerprint: string,
  customerId: string
) {
  const queryClient = useQueryClient();
  return useMutation({
    mutationFn: (request: ControlPlaneStageRequest) =>
      controlPlaneApi.changeCustomerStage(customerId, request),
    onSuccess: () => invalidateCustomerRelatedQueries(queryClient, operatorId, permFingerprint, customerId),
    onError: (err) => {
      if (err instanceof ApiError && err.status === 409) {
        void queryClient.invalidateQueries({
          queryKey: controlPlaneKeys.customerProfile(operatorId, permFingerprint, customerId)
        });
      }
    }
  });
}

export function useConvertCustomerMutation(
  operatorId: string,
  permFingerprint: string,
  customerId: string
) {
  const queryClient = useQueryClient();
  return useMutation({
    mutationFn: (request: ControlPlaneExpectedVersionRequest) =>
      controlPlaneApi.convertCustomer(customerId, request),
    onSuccess: () => invalidateCustomerRelatedQueries(queryClient, operatorId, permFingerprint, customerId),
    onError: (err) => {
      if (err instanceof ApiError && err.status === 409) {
        void queryClient.invalidateQueries({
          queryKey: controlPlaneKeys.customerProfile(operatorId, permFingerprint, customerId)
        });
      }
    }
  });
}

export function useReactivateCustomerMutation(
  operatorId: string,
  permFingerprint: string,
  customerId: string
) {
  const queryClient = useQueryClient();
  return useMutation({
    mutationFn: (request: ControlPlaneExpectedVersionRequest) =>
      controlPlaneApi.reactivateCustomer(customerId, request),
    onSuccess: () => invalidateCustomerRelatedQueries(queryClient, operatorId, permFingerprint, customerId),
    onError: (err) => {
      if (err instanceof ApiError && err.status === 409) {
        void queryClient.invalidateQueries({
          queryKey: controlPlaneKeys.customerProfile(operatorId, permFingerprint, customerId)
        });
      }
    }
  });
}

// --- Plans & Module Catalog ---

export function useControlPlaneModuleCatalog(
  operatorId: string,
  permFingerprint: string,
  enabled: boolean
) {
  return useQuery({
    queryKey: controlPlaneKeys.moduleCatalog(operatorId, permFingerprint),
    queryFn: ({ signal }) => controlPlaneApi.listModuleCatalog(signal),
    enabled: Boolean(operatorId && enabled),
    staleTime: 300_000,
    retry: shouldRetryAdminRead
  });
}

export function useControlPlanePlans(
  operatorId: string,
  permFingerprint: string,
  paramsOrEnabled: PlanListParams | boolean = true,
  enabledArg = true
) {
  const params = typeof paramsOrEnabled === "boolean" ? undefined : paramsOrEnabled;
  const enabled = typeof paramsOrEnabled === "boolean" ? paramsOrEnabled : enabledArg;
  return useQuery({
    queryKey: controlPlaneKeys.plans(operatorId, permFingerprint, params),
    queryFn: ({ signal }) => controlPlaneApi.listPlans(params, signal),
    enabled: Boolean(operatorId && enabled),
    staleTime: 30_000,
    retry: shouldRetryAdminRead
  });
}

export function useControlPlanePlanVersion(
  operatorId: string,
  permFingerprint: string,
  planId: string | undefined,
  version: number | null | undefined,
  enabled: boolean
) {
  return useQuery({
    queryKey: controlPlaneKeys.planVersion(operatorId, permFingerprint, planId ?? "", version ?? 0),
    queryFn: ({ signal }) => controlPlaneApi.getPlanVersion(planId!, version!, signal),
    enabled: Boolean(operatorId && enabled && planId && version && version >= 1),
    staleTime: 60_000,
    retry: shouldRetryAdminRead
  });
}

export function useSavePlanMutation(operatorId: string, permFingerprint: string) {
  const queryClient = useQueryClient();
  return useMutation({
    mutationFn: (args: { readonly planId?: string | undefined; readonly request: SaveControlPlanePlanRequest }) =>
      args.planId
        ? controlPlaneApi.updatePlan(args.planId, args.request)
        : controlPlaneApi.createPlan(args.request),
    onSuccess: () => {
      void queryClient.invalidateQueries({
        queryKey: ["control-plane", operatorId, permFingerprint, "plans"]
      });
    }
  });
}

export function usePublishPlanMutation(operatorId: string, permFingerprint: string) {
  const queryClient = useQueryClient();
  return useMutation({
    mutationFn: (args: { readonly planId: string; readonly expectedVersion: number }) =>
      controlPlaneApi.publishPlan(args.planId, args.expectedVersion),
    onSuccess: (_result, vars) => {
      void queryClient.invalidateQueries({
        queryKey: ["control-plane", operatorId, permFingerprint, "plans"]
      });
      void queryClient.invalidateQueries({
        queryKey: ["control-plane", operatorId, permFingerprint, "plan-version", vars.planId]
      });
    }
  });
}

// --- Provisioning ---

export function useCreateProvisioningMutation(operatorId: string, permFingerprint: string) {
  const queryClient = useQueryClient();
  return useMutation({
    mutationFn: (args: { readonly request: ControlPlaneProvisioningRequest; readonly idempotencyKey: string }) =>
      controlPlaneApi.createProvisioning(args.request, args.idempotencyKey),
    onSuccess: (op) => {
      void queryClient.invalidateQueries({
        queryKey: controlPlaneKeys.dashboard(operatorId, permFingerprint)
      });
      if (op.customerId) {
        void queryClient.invalidateQueries({
          queryKey: controlPlaneKeys.customerProfile(operatorId, permFingerprint, op.customerId)
        });
      }
    }
  });
}

export function useRetryProvisioningMutation(operatorId: string, permFingerprint: string) {
  const queryClient = useQueryClient();
  return useMutation({
    mutationFn: (operationId: string) => controlPlaneApi.retryProvisioning(operationId),
    onSuccess: (op) => {
      void queryClient.invalidateQueries({
        queryKey: controlPlaneKeys.dashboard(operatorId, permFingerprint)
      });
      if (op.customerId) {
        void queryClient.invalidateQueries({
          queryKey: controlPlaneKeys.customerProfile(operatorId, permFingerprint, op.customerId)
        });
      }
    }
  });
}

export function useResetProvisioningCredentialMutation() {
  return useMutation({
    mutationFn: (operationId: string) => controlPlaneApi.resetProvisioningAdminCredential(operationId)
  });
}

// --- Trials ---

export function useControlPlaneTrialSettings(
  operatorId: string,
  permFingerprint: string,
  enabled: boolean
) {
  return useQuery({
    queryKey: controlPlaneKeys.trialSettings(operatorId, permFingerprint),
    queryFn: ({ signal }) => controlPlaneApi.getTrialSettings(signal),
    enabled: Boolean(operatorId && enabled),
    staleTime: 30_000,
    retry: shouldRetryAdminRead
  });
}

export function useUpdateTrialSettingsMutation(operatorId: string, permFingerprint: string) {
  const queryClient = useQueryClient();
  return useMutation({
    mutationFn: (request: SetControlPlaneTrialSettingsRequest) => controlPlaneApi.updateTrialSettings(request),
    onSuccess: () => {
      void queryClient.invalidateQueries({
        queryKey: controlPlaneKeys.trialSettings(operatorId, permFingerprint)
      });
    }
  });
}

export function useControlPlaneTrials(
  operatorId: string,
  permFingerprint: string,
  params: TrialListParams,
  enabled: boolean
) {
  return useQuery({
    queryKey: controlPlaneKeys.trials(operatorId, permFingerprint, params),
    queryFn: ({ signal }) => controlPlaneApi.listTrials(params, signal),
    enabled: Boolean(operatorId && enabled),
    staleTime: 15_000,
    retry: shouldRetryAdminRead
  });
}

function invalidateCommercialQueries(
  queryClient: ReturnType<typeof useQueryClient>,
  operatorId: string,
  permFingerprint: string,
  customerId?: string
): void {
  void queryClient.invalidateQueries({ queryKey: ["control-plane", operatorId, permFingerprint, "trials"] });
  void queryClient.invalidateQueries({ queryKey: ["control-plane", operatorId, permFingerprint, "subscriptions"] });
  void queryClient.invalidateQueries({ queryKey: ["control-plane", operatorId, permFingerprint, "collections"] });
  void queryClient.invalidateQueries({ queryKey: controlPlaneKeys.dashboard(operatorId, permFingerprint) });
  if (customerId) {
    void queryClient.invalidateQueries({
      queryKey: controlPlaneKeys.customerProfile(operatorId, permFingerprint, customerId)
    });
  } else {
    void queryClient.invalidateQueries({
      queryKey: ["control-plane", operatorId, permFingerprint, "customer-profile"]
    });
  }
}

export function useIssueTrialMutation(operatorId: string, permFingerprint: string) {
  const queryClient = useQueryClient();
  return useMutation({
    mutationFn: (request: IssueControlPlaneTrialRequest) => controlPlaneApi.issueTrial(request),
    onSuccess: (trial) => invalidateCommercialQueries(queryClient, operatorId, permFingerprint, trial.customerId)
  });
}

export function useExtendTrialMutation(operatorId: string, permFingerprint: string) {
  const queryClient = useQueryClient();
  return useMutation({
    mutationFn: (args: { readonly trialId: string; readonly request: ExtendControlPlaneTrialRequest }) =>
      controlPlaneApi.extendTrial(args.trialId, args.request),
    onSuccess: (trial) => invalidateCommercialQueries(queryClient, operatorId, permFingerprint, trial.customerId)
  });
}

export function useEndTrialMutation(operatorId: string, permFingerprint: string) {
  const queryClient = useQueryClient();
  return useMutation({
    mutationFn: (args: { readonly trialId: string; readonly request: EndControlPlaneTrialRequest }) =>
      controlPlaneApi.endTrial(args.trialId, args.request),
    onSuccess: (trial) => invalidateCommercialQueries(queryClient, operatorId, permFingerprint, trial.customerId)
  });
}

export function useConvertTrialMutation(operatorId: string, permFingerprint: string) {
  const queryClient = useQueryClient();
  return useMutation({
    mutationFn: (args: { readonly trialId: string; readonly request: ConvertControlPlaneTrialRequest }) =>
      controlPlaneApi.convertTrial(args.trialId, args.request),
    onSuccess: (sub) => invalidateCommercialQueries(queryClient, operatorId, permFingerprint, sub.customerId)
  });
}

// --- Subscriptions ---

export function useControlPlaneSubscriptions(
  operatorId: string,
  permFingerprint: string,
  params: SubscriptionListParams,
  enabled: boolean
) {
  return useQuery({
    queryKey: controlPlaneKeys.subscriptions(operatorId, permFingerprint, params),
    queryFn: ({ signal }) => controlPlaneApi.listSubscriptions(params, signal),
    enabled: Boolean(operatorId && enabled),
    staleTime: 15_000,
    retry: shouldRetryAdminRead
  });
}

export function useIssueSubscriptionMutation(operatorId: string, permFingerprint: string) {
  const queryClient = useQueryClient();
  return useMutation({
    mutationFn: (request: IssueControlPlaneSubscriptionRequest) => controlPlaneApi.issueSubscription(request),
    onSuccess: (sub) => invalidateCommercialQueries(queryClient, operatorId, permFingerprint, sub.customerId)
  });
}

export function useTransitionSubscriptionMutation(operatorId: string, permFingerprint: string) {
  const queryClient = useQueryClient();
  return useMutation({
    mutationFn: (args: {
      readonly subscriptionId: string;
      readonly action: "suspend" | "reinstate" | "end";
      readonly request: TransitionControlPlaneSubscriptionRequest;
    }) => {
      if (args.action === "suspend") {
        return controlPlaneApi.suspendSubscription(args.subscriptionId, args.request);
      }
      if (args.action === "reinstate") {
        return controlPlaneApi.reinstateSubscription(args.subscriptionId, args.request);
      }
      return controlPlaneApi.endSubscription(args.subscriptionId, args.request);
    },
    onSuccess: (sub) => invalidateCommercialQueries(queryClient, operatorId, permFingerprint, sub.customerId)
  });
}

export function useRenewSubscriptionMutation(operatorId: string, permFingerprint: string) {
  const queryClient = useQueryClient();
  return useMutation({
    mutationFn: (args: { readonly subscriptionId: string; readonly request: RenewControlPlaneSubscriptionRequest }) =>
      controlPlaneApi.renewSubscription(args.subscriptionId, args.request),
    onSuccess: (sub) => invalidateCommercialQueries(queryClient, operatorId, permFingerprint, sub.customerId)
  });
}

export function useAmendSubscriptionMutation(operatorId: string, permFingerprint: string) {
  const queryClient = useQueryClient();
  return useMutation({
    mutationFn: (args: { readonly subscriptionId: string; readonly request: AmendControlPlaneSubscriptionRequest }) =>
      controlPlaneApi.amendSubscription(args.subscriptionId, args.request),
    onSuccess: (sub) => invalidateCommercialQueries(queryClient, operatorId, permFingerprint, sub.customerId)
  });
}

// --- Collections & Reminder Policy ---

export function useControlPlaneCollections(
  operatorId: string,
  permFingerprint: string,
  params: CollectionListParams,
  enabled: boolean
) {
  return useQuery({
    queryKey: controlPlaneKeys.collections(operatorId, permFingerprint, params),
    queryFn: ({ signal }) => controlPlaneApi.listCollections(params, signal),
    enabled: Boolean(operatorId && enabled),
    staleTime: 15_000,
    retry: shouldRetryAdminRead
  });
}

export function useSubscriptionCollections(
  operatorId: string,
  permFingerprint: string,
  subscriptionId: string | undefined,
  enabled: boolean
) {
  return useQuery({
    queryKey: controlPlaneKeys.subscriptionCollections(operatorId, permFingerprint, subscriptionId ?? ""),
    queryFn: ({ signal }) => controlPlaneApi.getSubscriptionCollections(subscriptionId!, signal),
    enabled: Boolean(operatorId && enabled && subscriptionId),
    staleTime: 10_000,
    retry: shouldRetryAdminRead
  });
}

function invalidateCollectionQueries(
  queryClient: ReturnType<typeof useQueryClient>,
  operatorId: string,
  permFingerprint: string,
  subscriptionId: string
): void {
  void queryClient.invalidateQueries({
    queryKey: controlPlaneKeys.subscriptionCollections(operatorId, permFingerprint, subscriptionId)
  });
  void queryClient.invalidateQueries({
    queryKey: ["control-plane", operatorId, permFingerprint, "collections"]
  });
  void queryClient.invalidateQueries({
    queryKey: ["control-plane", operatorId, permFingerprint, "subscriptions"]
  });
  void queryClient.invalidateQueries({
    queryKey: controlPlaneKeys.dashboard(operatorId, permFingerprint)
  });
}

export function useCreateInstallmentsMutation(operatorId: string, permFingerprint: string) {
  const queryClient = useQueryClient();
  return useMutation({
    mutationFn: (args: {
      readonly subscriptionId: string;
      readonly installments: readonly CollectionInstallmentRequest[];
    }) => controlPlaneApi.createInstallments(args.subscriptionId, args.installments),
    onSuccess: (_res, vars) => invalidateCollectionQueries(queryClient, operatorId, permFingerprint, vars.subscriptionId)
  });
}

export function useAmendInstallmentsMutation(operatorId: string, permFingerprint: string) {
  const queryClient = useQueryClient();
  return useMutation({
    mutationFn: (args: { readonly subscriptionId: string; readonly request: AmendCollectionScheduleRequest }) =>
      controlPlaneApi.amendInstallments(args.subscriptionId, args.request),
    onSuccess: (_res, vars) => invalidateCollectionQueries(queryClient, operatorId, permFingerprint, vars.subscriptionId)
  });
}

export function useRecordReceiptMutation(operatorId: string, permFingerprint: string) {
  const queryClient = useQueryClient();
  return useMutation({
    mutationFn: (args: { readonly subscriptionId: string; readonly request: RecordCollectionReceiptRequest }) =>
      controlPlaneApi.recordReceipt(args.subscriptionId, args.request),
    onSuccess: (_res, vars) => invalidateCollectionQueries(queryClient, operatorId, permFingerprint, vars.subscriptionId)
  });
}

export function useReverseReceiptMutation(operatorId: string, permFingerprint: string) {
  const queryClient = useQueryClient();
  return useMutation({
    mutationFn: (args: {
      readonly subscriptionId: string;
      readonly receiptId: string;
      readonly request: ControlPlaneReceiptReversalRequest;
    }) => controlPlaneApi.reverseReceipt(args.receiptId, args.request),
    onSuccess: (_res, vars) => invalidateCollectionQueries(queryClient, operatorId, permFingerprint, vars.subscriptionId)
  });
}

export function useControlPlaneReminderPolicy(
  operatorId: string,
  permFingerprint: string,
  enabled: boolean
) {
  return useQuery({
    queryKey: controlPlaneKeys.reminderPolicy(operatorId, permFingerprint),
    queryFn: ({ signal }) => controlPlaneApi.getReminderPolicy(signal),
    enabled: Boolean(operatorId && enabled),
    staleTime: 30_000,
    retry: shouldRetryAdminRead
  });
}

export function useUpdateReminderPolicyMutation(operatorId: string, permFingerprint: string) {
  const queryClient = useQueryClient();
  return useMutation({
    mutationFn: (request: SetControlPlaneReminderPolicyRequest) => controlPlaneApi.updateReminderPolicy(request),
    onSuccess: () => {
      void queryClient.invalidateQueries({
        queryKey: controlPlaneKeys.reminderPolicy(operatorId, permFingerprint)
      });
    }
  });
}

// --- FE-5: Operators, Operations, Company Restriction, Offboarding, Setup Readiness, Support ---

export function useControlPlaneAssignees(
  operatorId: string,
  permFingerprint: string,
  enabled: boolean,
  search?: string,
  page = 1
) {
  return useQuery({
    queryKey: controlPlaneKeys.assignees(operatorId, permFingerprint, search, page),
    queryFn: ({ signal }) => controlPlaneApi.listOperatorAssignees(search, page, 25, signal),
    enabled: Boolean(operatorId && enabled),
    staleTime: 60_000,
    retry: shouldRetryAdminRead
  });
}

export function useControlPlaneOperatorDisplay(operatorId: string, permFingerprint: string, identityId: string, enabled: boolean) {
  return useQuery({
    queryKey: controlPlaneKeys.operatorDisplay(operatorId, permFingerprint, identityId),
    queryFn: ({ signal }) => controlPlaneApi.getOperatorDisplay(identityId, signal),
    enabled: Boolean(operatorId && identityId && enabled),
    staleTime: 60_000,
    retry: shouldRetryAdminRead
  });
}

export function useControlPlaneOperatorDirectory(
  operatorId: string,
  permFingerprint: string,
  params: OperatorListParams,
  enabled: boolean
) {
  return useQuery({
    queryKey: controlPlaneKeys.operators(operatorId, permFingerprint, params),
    queryFn: ({ signal }) => controlPlaneApi.listOperators(params, undefined, signal),
    enabled: Boolean(operatorId && enabled),
    staleTime: 30_000,
    retry: shouldRetryAdminRead
  });
}

export function useControlPlaneOperatorCandidates(operatorId: string, permFingerprint: string, search: string, page: number, enabled: boolean) {
  return useQuery({
    queryKey: ["control-plane", operatorId, permFingerprint, "operator-candidates", search, page],
    queryFn: ({ signal }) => controlPlaneApi.listOperatorCandidates(search, page, signal),
    enabled: Boolean(operatorId && enabled),
    staleTime: 0,
    retry: shouldRetryAdminRead
  });
}

export function useControlPlaneOperatorHistory(operatorId: string, permFingerprint: string, targetIdentityId: string | undefined, page: number, enabled: boolean) {
  return useQuery({
    queryKey: controlPlaneKeys.operatorHistory(operatorId, permFingerprint, targetIdentityId, page),
    queryFn: ({ signal }) => controlPlaneApi.listOperatorHistory(targetIdentityId, page, 20, signal),
    enabled: Boolean(operatorId && enabled),
    staleTime: 30_000,
    retry: shouldRetryAdminRead
  });
}

export function useUpdateOperatorPermissionsMutation(operatorId: string, permFingerprint: string) {
  const queryClient = useQueryClient();
  return useMutation({
    mutationFn: (args: { readonly identityId: string; readonly request: UpdateControlPlaneOperatorPermissionsRequest }) =>
      controlPlaneApi.updateOperatorPermissions(args.identityId, args.request),
    onSuccess: () => {
      void queryClient.invalidateQueries({
        queryKey: ["control-plane", operatorId, permFingerprint, "operators"]
      });
      void queryClient.invalidateQueries({ queryKey: ["control-plane", operatorId, permFingerprint, "operator-history"] });
      void queryClient.invalidateQueries({ queryKey: ["control-plane", operatorId, permFingerprint, "operator-candidates"] });
    }
  });
}

export function useCreateOperatorMutation(operatorId: string, permFingerprint: string) {
  const queryClient = useQueryClient();
  return useMutation({
    mutationFn: controlPlaneApi.createOperator,
    onSuccess: () => {
      void queryClient.invalidateQueries({ queryKey: ["control-plane", operatorId, permFingerprint, "operators"] });
      void queryClient.invalidateQueries({ queryKey: ["control-plane", operatorId, permFingerprint, "operator-history"] });
      void queryClient.invalidateQueries({ queryKey: ["control-plane", operatorId, permFingerprint, "operator-candidates"] });
    }
  });
}

export function useControlPlaneExpiryJobStatus(
  operatorId: string,
  permFingerprint: string,
  enabled: boolean
) {
  return useQuery({
    queryKey: controlPlaneKeys.expiryJob(operatorId, permFingerprint),
    queryFn: ({ signal }) => controlPlaneApi.getExpiryJobStatus(signal),
    enabled: Boolean(operatorId && enabled),
    staleTime: 30_000,
    retry: shouldRetryAdminRead
  });
}

export function useTenantAccessRestriction(
  operatorId: string,
  permFingerprint: string,
  tenantId: string | undefined,
  enabled: boolean
) {
  return useQuery({
    queryKey: controlPlaneKeys.accessRestriction(operatorId, permFingerprint, tenantId ?? ""),
    queryFn: ({ signal }) => controlPlaneApi.getTenantAccessRestriction(tenantId!, signal),
    enabled: Boolean(operatorId && tenantId && enabled),
    staleTime: 15_000,
    retry: shouldRetryAdminRead
  });
}

export function useSetTenantAccessRestrictionMutation(
  operatorId: string,
  permFingerprint: string,
  tenantId: string,
  customerId?: string
) {
  const queryClient = useQueryClient();
  return useMutation({
    mutationFn: (request: SetControlPlaneAccessRestrictionRequest) =>
      controlPlaneApi.setTenantAccessRestriction(tenantId, request),
    onSuccess: () => {
      void queryClient.invalidateQueries({
        queryKey: controlPlaneKeys.accessRestriction(operatorId, permFingerprint, tenantId)
      });
      void queryClient.invalidateQueries({
        queryKey: ["control-plane", operatorId, permFingerprint, "support-access", tenantId]
      });
      void queryClient.invalidateQueries({
        queryKey: controlPlaneKeys.dashboard(operatorId, permFingerprint)
      });
      if (customerId) {
        void queryClient.invalidateQueries({
          queryKey: controlPlaneKeys.customerProfile(operatorId, permFingerprint, customerId)
        });
      }
    }
  });
}

export function useOffboardCustomerMutation(
  operatorId: string,
  permFingerprint: string,
  customerId: string,
  tenantId: string
) {
  const queryClient = useQueryClient();
  return useMutation({
    mutationFn: (request: ControlPlaneCustomerOffboardingRequest) =>
      controlPlaneApi.offboardCustomer(customerId, request),
    onSuccess: () => {
      void queryClient.invalidateQueries({
        queryKey: controlPlaneKeys.customerProfile(operatorId, permFingerprint, customerId)
      });
      void queryClient.invalidateQueries({
        queryKey: ["control-plane", operatorId, permFingerprint, "customers"]
      });
      void queryClient.invalidateQueries({
        queryKey: controlPlaneKeys.accessRestriction(operatorId, permFingerprint, tenantId)
      });
      void queryClient.invalidateQueries({
        queryKey: ["control-plane", operatorId, permFingerprint, "support-access", tenantId]
      });
      void queryClient.invalidateQueries({
        queryKey: controlPlaneKeys.dashboard(operatorId, permFingerprint)
      });
    }
  });
}

export function useTenantSetupReadiness(
  operatorId: string,
  permFingerprint: string,
  tenantId: string | undefined,
  enabled: boolean
) {
  return useQuery({
    queryKey: controlPlaneKeys.setupReadiness(operatorId, permFingerprint, tenantId ?? ""),
    queryFn: ({ signal }) => controlPlaneApi.getTenantSetupReadiness(tenantId!, signal),
    enabled: Boolean(operatorId && tenantId && enabled),
    staleTime: 20_000,
    retry: shouldRetryAdminRead
  });
}

export function useTenantSupportAccess(
  operatorId: string,
  permFingerprint: string,
  tenantId: string | undefined,
  page = 1,
  pageSize = 20,
  enabled = true
) {
  return useQuery({
    queryKey: controlPlaneKeys.supportAccess(operatorId, permFingerprint, tenantId ?? "", page, pageSize),
    queryFn: ({ signal }) => controlPlaneApi.listTenantSupportAccess(tenantId!, page, pageSize, signal),
    enabled: Boolean(operatorId && tenantId && enabled),
    staleTime: 15_000,
    retry: shouldRetryAdminRead
  });
}

export function useRequestSupportAccessMutation(
  operatorId: string,
  permFingerprint: string,
  tenantId: string
) {
  const queryClient = useQueryClient();
  return useMutation({
    mutationFn: (request: ControlPlaneSupportAccessRequest) =>
      controlPlaneApi.requestTenantSupportAccess(tenantId, request),
    onSuccess: () => {
      void queryClient.invalidateQueries({
        queryKey: ["control-plane", operatorId, permFingerprint, "support-access", tenantId]
      });
    }
  });
}

export function useApproveSupportAccessMutation(
  operatorId: string,
  permFingerprint: string,
  tenantId: string
) {
  const queryClient = useQueryClient();
  return useMutation({
    mutationFn: (grantId: string) => controlPlaneApi.approveTenantSupportAccess(tenantId, grantId),
    onSuccess: () => {
      void queryClient.invalidateQueries({
        queryKey: ["control-plane", operatorId, permFingerprint, "support-access", tenantId]
      });
    }
  });
}

export function useRevokeSupportAccessMutation(
  operatorId: string,
  permFingerprint: string,
  tenantId: string
) {
  const queryClient = useQueryClient();
  return useMutation({
    mutationFn: (grantId: string) => controlPlaneApi.revokeTenantSupportAccess(tenantId, grantId),
    onSuccess: () => {
      void queryClient.invalidateQueries({
        queryKey: ["control-plane", operatorId, permFingerprint, "support-access", tenantId]
      });
      void queryClient.invalidateQueries({
        queryKey: ["control-plane", operatorId, permFingerprint, "support-cases", tenantId]
      });
    }
  });
}

export function useTenantSupportCases(
  operatorId: string,
  permFingerprint: string,
  tenantId: string | undefined,
  grantId: string | undefined,
  page = 1,
  pageSize = 20,
  enabled = true
) {
  return useQuery({
    queryKey: controlPlaneKeys.supportCases(operatorId, permFingerprint, tenantId ?? "", grantId ?? "", page, pageSize),
    queryFn: ({ signal }) => controlPlaneApi.listTenantSupportCases(tenantId!, grantId!, page, pageSize, signal),
    enabled: Boolean(operatorId && tenantId && grantId && enabled),
    staleTime: 15_000,
    retry: false
  });
}

export function useTenantSupportCaseDetail(
  operatorId: string,
  permFingerprint: string,
  tenantId: string | undefined,
  caseId: string | undefined,
  grantId: string | undefined,
  enabled = true
) {
  return useQuery({
    queryKey: controlPlaneKeys.supportCaseDetail(operatorId, permFingerprint, tenantId ?? "", caseId ?? "", grantId ?? ""),
    queryFn: ({ signal }) => controlPlaneApi.getTenantSupportCase(tenantId!, caseId!, grantId!, signal),
    enabled: Boolean(operatorId && tenantId && caseId && grantId && enabled),
    staleTime: 15_000,
    retry: false
  });
}
