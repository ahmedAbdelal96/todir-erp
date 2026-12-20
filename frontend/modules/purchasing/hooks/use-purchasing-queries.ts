import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { purchasingApi } from "../services/purchasing-api.ts";
import { notificationKeys } from "../../../core/api/use-notification-inbox.ts";
import { generateKey } from "../../../core/api/http-client.ts";
import type {
  CreatePurchaseOrderRequest,
  UpdatePurchaseOrderRequest,
  PurchaseOrderCommandRequest,
  CreateSupplierInvoiceRequest,
  SupplierPurchaseProfileRequest,
  PurchaseSettingsRequest,
  ReceivePurchaseOrderRequest,
  MatchPurchaseOrderRequest,
  CreateSupplierReturnRequest,
  ApproveAndBillRequest,
  ReceiveAndBillRequest
} from "../types.ts";

export const purchasingKeys = {
  all: ["purchasing"] as const,
  orders: (entityId: string) => [...purchasingKeys.all, "orders", entityId] as const,
  orderList: (entityId: string, params?: { state?: string | null | undefined; search?: string | null | undefined; page?: number | null | undefined; pageSize?: number | null | undefined; branchId?: string | null | undefined }) =>
    [...purchasingKeys.orders(entityId), params] as const,
  managementSummary: (entityId: string, branchId?: string) => [...purchasingKeys.orders(entityId), "management-summary", branchId ?? "all-branches"] as const,
  orderDetail: (entityId: string, id: string) => [...purchasingKeys.all, "order", entityId, id] as const,
  supplierProfile: (entityId: string, supplierId: string) => [...purchasingKeys.all, "supplier-profile", entityId, supplierId] as const,
  settings: (entityId: string) => [...purchasingKeys.all, "settings", entityId] as const,
  myWork: (tenantId: string, membershipId: string, entityId: string, before?: string | null, beforeId?: string | null) => [...purchasingKeys.all, "my-work", tenantId, membershipId, entityId, before ?? "first", beforeId ?? ""] as const,
  myWorkItem: (tenantId: string, membershipId: string, entityId: string, id: string) => [...purchasingKeys.all, "my-work-item", tenantId, membershipId, entityId, id] as const,
  responsibility: (entityId: string) => [...purchasingKeys.all, "approval-responsibility", entityId] as const,
  legacyApprovalRecovery: (entityId: string, page: number) => [...purchasingKeys.responsibility(entityId), "legacy-pending", page] as const,
  responsibilityCandidates: (entityId: string, search: string) => [...purchasingKeys.all, "approval-responsibility-candidates", entityId, search] as const,
  returns: (entityId: string) => [...purchasingKeys.all, "returns", entityId] as const,
  returnDetail: (entityId: string, id: string) => [...purchasingKeys.all, "return", entityId, id] as const
};

export function usePurchaseOrders(
  entityId: string,
  params?: { state?: string | null | undefined; search?: string | null | undefined; page?: number | null | undefined; pageSize?: number | null | undefined; branchId?: string | null | undefined }
) {
  return useQuery({
    queryKey: purchasingKeys.orderList(entityId, params),
    queryFn: () => purchasingApi.listPurchaseOrders(entityId, params),
    enabled: Boolean(entityId)
  });
}

export function usePurchaseOrderManagementSummary(entityId: string, branchId?: string, enabled = true) {
  return useQuery({
    queryKey: purchasingKeys.managementSummary(entityId, branchId),
    queryFn: () => purchasingApi.getManagementSummary(entityId, branchId),
    enabled: Boolean(entityId && enabled)
  });
}

export function usePurchaseOrderDetail(entityId: string, id: string) {
  return useQuery({
    queryKey: purchasingKeys.orderDetail(entityId, id),
    queryFn: () => purchasingApi.getPurchaseOrder(entityId, id),
    enabled: Boolean(entityId && id)
  });
}

export function useCreatePurchaseOrderMutation(entityId: string) {
  const queryClient = useQueryClient();
  return useMutation({
    mutationFn: (request: CreatePurchaseOrderRequest) => purchasingApi.createPurchaseOrder(entityId, request),
    onSuccess: () => {
      queryClient.invalidateQueries({ queryKey: purchasingKeys.orders(entityId) });
    }
  });
}

export function useUpdatePurchaseOrderMutation(entityId: string, id: string) {
  const queryClient = useQueryClient();
  return useMutation({
    mutationFn: (request: UpdatePurchaseOrderRequest) => purchasingApi.updatePurchaseOrder(entityId, id, request),
    onSuccess: () => {
      queryClient.invalidateQueries({ queryKey: purchasingKeys.orders(entityId) });
      queryClient.invalidateQueries({ queryKey: purchasingKeys.orderDetail(entityId, id) });
    }
  });
}

export function useAmendPurchaseOrderMutation(entityId: string, id: string) {
  const queryClient = useQueryClient();
  return useMutation({
    mutationFn: (request: UpdatePurchaseOrderRequest) => purchasingApi.amendPurchaseOrder(entityId, id, request),
    onSuccess: () => {
      queryClient.invalidateQueries({ queryKey: purchasingKeys.orders(entityId) });
      queryClient.invalidateQueries({ queryKey: purchasingKeys.orderDetail(entityId, id) });
    }
  });
}

export function useApprovePurchaseOrderMutation(entityId: string, id: string) {
  const queryClient = useQueryClient();
  return useMutation({
    mutationFn: (request: PurchaseOrderCommandRequest) => purchasingApi.approvePurchaseOrder(entityId, id, request),
    onSuccess: () => {
      queryClient.invalidateQueries({ queryKey: purchasingKeys.orders(entityId) });
      queryClient.invalidateQueries({ queryKey: purchasingKeys.orderDetail(entityId, id) });
    }
  });
}

export function useIssuePurchaseOrderMutation(entityId: string, id: string) {
  const queryClient = useQueryClient();
  return useMutation({
    mutationFn: (request: PurchaseOrderCommandRequest) => purchasingApi.issuePurchaseOrder(entityId, id, request),
    onSuccess: () => {
      queryClient.invalidateQueries({ queryKey: purchasingKeys.orders(entityId) });
      queryClient.invalidateQueries({ queryKey: purchasingKeys.orderDetail(entityId, id) });
    }
  });
}

export function useRejectPurchaseOrderMutation(entityId: string, id: string) {
  const queryClient = useQueryClient();
  return useMutation({
    mutationFn: (request: PurchaseOrderCommandRequest) => purchasingApi.rejectPurchaseOrder(entityId, id, request),
    onSuccess: () => {
      queryClient.invalidateQueries({ queryKey: purchasingKeys.orders(entityId) });
      queryClient.invalidateQueries({ queryKey: purchasingKeys.orderDetail(entityId, id) });
    }
  });
}

export function useCancelRemainingPurchaseOrderMutation(entityId: string, id: string) {
  const queryClient = useQueryClient();
  return useMutation({
    mutationFn: (request: PurchaseOrderCommandRequest) => purchasingApi.cancelRemainingPurchaseOrder(entityId, id, request),
    onSuccess: () => {
      queryClient.invalidateQueries({ queryKey: purchasingKeys.orders(entityId) });
      queryClient.invalidateQueries({ queryKey: purchasingKeys.orderDetail(entityId, id) });
    }
  });
}

export function useCloseShortPurchaseOrderMutation(entityId: string, id: string) {
  const queryClient = useQueryClient();
  return useMutation({
    mutationFn: (request: PurchaseOrderCommandRequest) => purchasingApi.closeShortPurchaseOrder(entityId, id, request),
    onSuccess: () => {
      queryClient.invalidateQueries({ queryKey: purchasingKeys.orders(entityId) });
      queryClient.invalidateQueries({ queryKey: purchasingKeys.orderDetail(entityId, id) });
    }
  });
}

export function useReceivePurchaseOrderMutation(entityId: string, id: string) {
  const queryClient = useQueryClient();
  return useMutation({
    mutationFn: (request: ReceivePurchaseOrderRequest) => purchasingApi.receivePurchaseOrder(entityId, id, request),
    onSuccess: () => {
      queryClient.invalidateQueries({ queryKey: purchasingKeys.orders(entityId) });
      queryClient.invalidateQueries({ queryKey: purchasingKeys.orderDetail(entityId, id) });
    }
  });
}

export function useCreateSupplierInvoiceMutation(entityId: string, id: string) {
  const queryClient = useQueryClient();
  return useMutation({
    mutationFn: (request: CreateSupplierInvoiceRequest) => purchasingApi.createSupplierInvoice(entityId, id, request),
    onSuccess: () => {
      queryClient.invalidateQueries({ queryKey: purchasingKeys.orders(entityId) });
      queryClient.invalidateQueries({ queryKey: purchasingKeys.orderDetail(entityId, id) });
    }
  });
}

export function useApproveAndBillMutation(entityId: string, id: string) {
  const queryClient = useQueryClient();
  return useMutation({
    mutationFn: (request: ApproveAndBillRequest) => purchasingApi.approveAndBill(entityId, id, request),
    onSuccess: () => {
      queryClient.invalidateQueries({ queryKey: purchasingKeys.orders(entityId) });
      queryClient.invalidateQueries({ queryKey: purchasingKeys.orderDetail(entityId, id) });
    }
  });
}

export function useReceiveAndBillMutation(entityId: string, id: string) {
  const queryClient = useQueryClient();
  return useMutation({
    mutationFn: (request: ReceiveAndBillRequest) => purchasingApi.receiveAndBill(entityId, id, request),
    onSuccess: () => {
      queryClient.invalidateQueries({ queryKey: purchasingKeys.orders(entityId) });
      queryClient.invalidateQueries({ queryKey: purchasingKeys.orderDetail(entityId, id) });
    }
  });
}

export function useMatchPurchaseOrderMutation(entityId: string, id: string) {
  const queryClient = useQueryClient();
  return useMutation({
    mutationFn: (request: MatchPurchaseOrderRequest) => purchasingApi.matchPurchaseOrder(entityId, id, request),
    onSuccess: () => {
      queryClient.invalidateQueries({ queryKey: purchasingKeys.orders(entityId) });
      queryClient.invalidateQueries({ queryKey: purchasingKeys.orderDetail(entityId, id) });
    }
  });
}

export function useSupplierProfile(entityId: string, supplierId: string) {
  return useQuery({
    queryKey: purchasingKeys.supplierProfile(entityId, supplierId),
    queryFn: () => purchasingApi.getSupplierProfile(entityId, supplierId),
    enabled: Boolean(entityId && supplierId)
  });
}

export function useSaveSupplierProfileMutation(entityId: string, supplierId: string) {
  const queryClient = useQueryClient();
  return useMutation({
    mutationFn: (request: SupplierPurchaseProfileRequest) => purchasingApi.saveSupplierProfile(entityId, supplierId, request),
    onSuccess: () => {
      queryClient.invalidateQueries({ queryKey: purchasingKeys.supplierProfile(entityId, supplierId) });
    }
  });
}

export function usePurchasingSettings(entityId: string) {
  return useQuery({
    queryKey: purchasingKeys.settings(entityId),
    queryFn: () => purchasingApi.getSettings(entityId),
    enabled: Boolean(entityId)
  });
}

export function useSavePurchasingSettingsMutation(entityId: string) {
  const queryClient = useQueryClient();
  return useMutation({
    mutationFn: (request: PurchaseSettingsRequest) => purchasingApi.saveSettings(entityId, request),
    onSuccess: () => {
      queryClient.invalidateQueries({ queryKey: purchasingKeys.settings(entityId) });
    }
  });
}

export function usePurchasingMyWork(tenantId: string, membershipId: string, entityId: string, before?: string | null, beforeId?: string | null) {
  return useQuery({
    queryKey: purchasingKeys.myWork(tenantId, membershipId, entityId, before, beforeId),
    queryFn: () => purchasingApi.listMyWork(entityId, before, beforeId),
    enabled: Boolean(tenantId && membershipId && entityId),
    staleTime: 15_000,
    refetchOnWindowFocus: true
  });
}

export function usePurchasingMyWorkItem(tenantId: string, membershipId: string, entityId: string, id: string | null) {
  return useQuery({
    queryKey: purchasingKeys.myWorkItem(tenantId, membershipId, entityId, id ?? ""),
    queryFn: () => purchasingApi.getMyWorkItem(entityId, id!),
    enabled: Boolean(tenantId && membershipId && entityId && id),
    staleTime: 10_000,
    refetchOnWindowFocus: true
  });
}

export function useDecideRequisitionMutation(tenantId: string, membershipId: string, entityId: string, id: string) {
  const client = useQueryClient();
  return useMutation({
    mutationFn: (request: { decision: "approve" | "reject"; version: number; reason: string }) =>
      purchasingApi.decideRequisition(entityId, id, request.decision, {
        version: request.version,
        reason: request.reason,
        idempotencyKey: generateKey()
      }),
    onSuccess: async () => {
      await Promise.all([
        client.invalidateQueries({ queryKey: [...purchasingKeys.all, "my-work", tenantId, membershipId, entityId] }),
        client.invalidateQueries({ queryKey: notificationKeys.list(tenantId, membershipId, entityId) })
      ]);
    }
  });
}

export function useApprovalResponsibility(entityId: string) {
  return useQuery({
    queryKey: purchasingKeys.responsibility(entityId),
    queryFn: () => purchasingApi.getApprovalResponsibility(entityId),
    enabled: Boolean(entityId),
    refetchOnWindowFocus: true
  });
}

export function useApprovalResponsibilityCandidates(entityId: string, search: string, page = 1) {
  return useQuery({
    queryKey: [...purchasingKeys.responsibilityCandidates(entityId, search), page],
    queryFn: () => purchasingApi.getApprovalResponsibilityCandidates(entityId, search, page),
    enabled: Boolean(entityId),
    staleTime: 15_000
  });
}

export function useApprovalResponsibilityHistory(entityId: string, page: number) {
  return useQuery({
    queryKey: [...purchasingKeys.responsibility(entityId), "history", page],
    queryFn: () => purchasingApi.getApprovalResponsibilityHistory(entityId, page),
    enabled: Boolean(entityId),
    staleTime: 30_000
  });
}

export function useLegacyApprovalRecovery(entityId: string, page = 1) {
  return useQuery({
    queryKey: purchasingKeys.legacyApprovalRecovery(entityId, page),
    queryFn: () => purchasingApi.getLegacyApprovalRecovery(entityId, page),
    enabled: Boolean(entityId),
    refetchOnWindowFocus: true
  });
}

export function useRecoverLegacyApproval(entityId: string) {
  const client = useQueryClient();
  return useMutation({
    mutationFn: (request: { id: string; command: PurchaseOrderCommandRequest }) =>
      purchasingApi.recoverLegacyApproval(entityId, request.id, request.command),
    onSuccess: async () => {
      await Promise.all([
        client.invalidateQueries({ queryKey: purchasingKeys.responsibility(entityId) }),
        client.invalidateQueries({ queryKey: purchasingKeys.all }),
        client.invalidateQueries({ queryKey: notificationKeys.all })
      ]);
    }
  });
}

export function useSaveApprovalResponsibility(entityId: string) {
  const client = useQueryClient();
  return useMutation({
    mutationFn: (request: import("../types.ts").SaveApprovalResponsibilityRequest) => purchasingApi.saveApprovalResponsibility(entityId, request),
    onSuccess: () => client.invalidateQueries({ queryKey: purchasingKeys.responsibility(entityId) })
  });
}

export function useRevokeApprovalResponsibility(entityId: string) {
  const client = useQueryClient();
  return useMutation({
    mutationFn: (request: { expectedVersion: number; reason: string }) => purchasingApi.revokeApprovalResponsibility(entityId, request.expectedVersion, request.reason),
    onSuccess: () => client.invalidateQueries({ queryKey: purchasingKeys.responsibility(entityId) })
  });
}

export function useCreateSupplierReturnMutation(entityId: string, orderId: string) {
  const queryClient = useQueryClient();
  return useMutation({
    mutationFn: (request: CreateSupplierReturnRequest) => purchasingApi.createReturn(entityId, orderId, request),
    onSuccess: () => {
      queryClient.invalidateQueries({ queryKey: purchasingKeys.returns(entityId) });
      queryClient.invalidateQueries({ queryKey: purchasingKeys.orderDetail(entityId, orderId) });
    }
  });
}

export function useSupplierReturnDetail(entityId: string, id: string) {
  return useQuery({
    queryKey: purchasingKeys.returnDetail(entityId, id),
    queryFn: () => purchasingApi.getReturn(entityId, id),
    enabled: Boolean(entityId && id)
  });
}

export function useApproveSupplierReturnMutation(entityId: string, id: string) {
  const queryClient = useQueryClient();
  return useMutation({
    mutationFn: (request: PurchaseOrderCommandRequest) => purchasingApi.approveReturn(entityId, id, request),
    onSuccess: () => {
      queryClient.invalidateQueries({ queryKey: purchasingKeys.returns(entityId) });
      queryClient.invalidateQueries({ queryKey: purchasingKeys.returnDetail(entityId, id) });
    }
  });
}

export function useExecuteSupplierReturnMutation(entityId: string, id: string) {
  const queryClient = useQueryClient();
  return useMutation({
    mutationFn: () => purchasingApi.executeReturn(entityId, id),
    onSuccess: () => {
      queryClient.invalidateQueries({ queryKey: purchasingKeys.returns(entityId) });
      queryClient.invalidateQueries({ queryKey: purchasingKeys.returnDetail(entityId, id) });
    }
  });
}
