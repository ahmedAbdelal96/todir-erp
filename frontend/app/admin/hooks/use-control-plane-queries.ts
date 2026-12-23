import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { ApiError } from "../../../core/api/http-client.ts";
import {
  controlPlaneApi,
  type ControlPlaneActivityRequest,
  type ControlPlaneAssignmentRequest,
  type ControlPlaneExpectedVersionRequest,
  type ControlPlaneStageRequest,
  type CreateControlPlaneCustomerRequest,
  type CustomerListParams,
  type InquiryListParams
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
  operators: (operatorId: string, permFingerprint: string) =>
    ["control-plane", operatorId, permFingerprint, "operators"] as const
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
