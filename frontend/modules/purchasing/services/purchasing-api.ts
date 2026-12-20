import { httpClient } from "../../../core/api/http-client.ts";
import type {
  CreatePurchaseOrderRequest,
  UpdatePurchaseOrderRequest,
  PurchaseOrderCommandRequest,
  CreateSupplierInvoiceRequest,
  SupplierPurchaseProfileRequest,
  SupplierPurchaseProfileView,
  PurchaseSettingsRequest,
  PurchaseSettingsView,
  ReceivePurchaseOrderRequest,
  PurchaseReceiptResult,
  MatchPurchaseOrderRequest,
  PurchaseMatchView,
  CreateSupplierReturnRequest,
  SupplierReturnView,
  PurchaseOrderView,
  PurchaseOrderPage,
  ApproveAndBillRequest,
  ReceiveAndBillRequest,
  PurchaseRequisitionWorkPage,
  ApprovalResponsibilityConfiguration,
  ApprovalResponsibilityCandidatesPage,
  ApprovalResponsibilityHistoryPage,
  SaveApprovalResponsibilityRequest,
  LegacyPurchaseRequisitionRecoveryPage,
  PurchaseOrderManagementSummary
} from "../types.ts";

const BASE = "/api/v1/purchasing";

function entityPath(entityId: string, path: string): string {
  return `${BASE}/legal-entities/${encodeURIComponent(entityId)}${path}`;
}

export const purchasingApi = {
  listPurchaseOrders: (
    entityId: string,
    params?: { state?: string | null | undefined; search?: string | null | undefined; page?: number | null | undefined; pageSize?: number | null | undefined; branchId?: string | null | undefined }
  ): Promise<PurchaseOrderPage> => {
    const searchParams = new URLSearchParams();
    if (params?.state) searchParams.set("state", params.state);
    if (params?.branchId) searchParams.set("branchId", params.branchId);
    if (params?.search) searchParams.set("search", params.search);
    if (params?.page != null) searchParams.set("page", String(params.page));
    if (params?.pageSize != null) searchParams.set("pageSize", String(params.pageSize));
    const query = searchParams.toString();
    return httpClient<PurchaseOrderPage>(entityPath(entityId, `/purchase-orders${query ? `?${query}` : ""}`));
  },

  getManagementSummary: (entityId: string, branchId?: string): Promise<PurchaseOrderManagementSummary> => {
    const params = new URLSearchParams();
    if (branchId) params.set("branchId", branchId);
    const query = params.toString();
    return httpClient<PurchaseOrderManagementSummary>(entityPath(entityId, `/purchase-orders/management-summary${query ? `?${query}` : ""}`));
  },

  getPurchaseOrder: (entityId: string, id: string): Promise<PurchaseOrderView> =>
    httpClient<PurchaseOrderView>(entityPath(entityId, `/purchase-orders/${encodeURIComponent(id)}`)),

  listMyWork: (entityId: string, before?: string | null, beforeId?: string | null): Promise<PurchaseRequisitionWorkPage> => {
    const params = new URLSearchParams({ pageSize: "25" });
    if (before && beforeId) { params.set("before", before); params.set("beforeId", beforeId); }
    return httpClient<PurchaseRequisitionWorkPage>(entityPath(entityId, `/my-work?${params.toString()}`), { legalEntityId: entityId });
  },

  getMyWorkItem: (entityId: string, requisitionId: string): Promise<import("../types.ts").PurchaseRequisitionWorkItem> =>
    httpClient(entityPath(entityId, `/my-work/${encodeURIComponent(requisitionId)}`), { legalEntityId: entityId }),

  decideRequisition: (entityId: string, id: string, decision: "approve" | "reject", request: PurchaseOrderCommandRequest): Promise<number> =>
    httpClient<number>(entityPath(entityId, `/purchase-requisitions/${encodeURIComponent(id)}/${decision}`), {
      method: "POST", body: JSON.stringify(request), idempotencyKey: request.idempotencyKey, legalEntityId: entityId
    }),

  getApprovalResponsibility: (entityId: string): Promise<ApprovalResponsibilityConfiguration> =>
    httpClient<ApprovalResponsibilityConfiguration>(entityPath(entityId, "/approval-responsibility"), { legalEntityId: entityId }),

  getApprovalResponsibilityCandidates: (entityId: string, search = "", page = 1): Promise<ApprovalResponsibilityCandidatesPage> => {
    const params = new URLSearchParams({ page: String(page), pageSize: "50" });
    if (search.trim()) params.set("search", search.trim());
    return httpClient<ApprovalResponsibilityCandidatesPage>(entityPath(entityId, `/approval-responsibility/candidates?${params.toString()}`), { legalEntityId: entityId });
  },

  getApprovalResponsibilityHistory: (entityId: string, page = 1): Promise<ApprovalResponsibilityHistoryPage> => {
    const params = new URLSearchParams({ page: String(page), pageSize: "10" });
    return httpClient<ApprovalResponsibilityHistoryPage>(entityPath(entityId, `/approval-responsibility/history?${params.toString()}`), { legalEntityId: entityId });
  },

  getLegacyApprovalRecovery: (entityId: string, page = 1): Promise<LegacyPurchaseRequisitionRecoveryPage> =>
    httpClient<LegacyPurchaseRequisitionRecoveryPage>(entityPath(entityId, `/approval-responsibility/legacy-pending?page=${page}&pageSize=10`), { legalEntityId: entityId }),

  recoverLegacyApproval: (entityId: string, id: string, request: PurchaseOrderCommandRequest): Promise<number> =>
    httpClient<number>(entityPath(entityId, `/approval-responsibility/legacy-pending/${encodeURIComponent(id)}/recover`), {
      method: "POST", body: JSON.stringify(request), idempotencyKey: request.idempotencyKey, legalEntityId: entityId
    }),

  saveApprovalResponsibility: (entityId: string, request: SaveApprovalResponsibilityRequest): Promise<ApprovalResponsibilityConfiguration> =>
    httpClient<ApprovalResponsibilityConfiguration>(entityPath(entityId, "/approval-responsibility"), {
      method: "PUT", body: JSON.stringify(request), legalEntityId: entityId
    }),

  revokeApprovalResponsibility: (entityId: string, expectedVersion: number, reason: string): Promise<void> =>
    httpClient<void>(entityPath(entityId, "/approval-responsibility/revoke"), {
      method: "POST", body: JSON.stringify({ expectedVersion, reason }), legalEntityId: entityId
    }),

  createPurchaseOrder: (entityId: string, request: CreatePurchaseOrderRequest): Promise<string> =>
    httpClient<string>(entityPath(entityId, "/purchase-orders"), {
      method: "POST",
      body: JSON.stringify(request)
    }),

  updatePurchaseOrder: (entityId: string, id: string, request: UpdatePurchaseOrderRequest): Promise<number> =>
    httpClient<number>(entityPath(entityId, `/purchase-orders/${encodeURIComponent(id)}`), {
      method: "PUT",
      body: JSON.stringify(request)
    }),

  amendPurchaseOrder: (entityId: string, id: string, request: UpdatePurchaseOrderRequest): Promise<number> =>
    httpClient<number>(entityPath(entityId, `/purchase-orders/${encodeURIComponent(id)}/amend`), {
      method: "POST",
      body: JSON.stringify(request)
    }),

  approvePurchaseOrder: (entityId: string, id: string, request: PurchaseOrderCommandRequest): Promise<number> =>
    httpClient<number>(entityPath(entityId, `/purchase-orders/${encodeURIComponent(id)}/approve`), {
      method: "POST",
      body: JSON.stringify(request)
    }),

  issuePurchaseOrder: (entityId: string, id: string, request: PurchaseOrderCommandRequest): Promise<number> =>
    httpClient<number>(entityPath(entityId, `/purchase-orders/${encodeURIComponent(id)}/issue`), {
      method: "POST",
      body: JSON.stringify(request)
    }),

  rejectPurchaseOrder: (entityId: string, id: string, request: PurchaseOrderCommandRequest): Promise<number> =>
    httpClient<number>(entityPath(entityId, `/purchase-orders/${encodeURIComponent(id)}/reject`), {
      method: "POST",
      body: JSON.stringify(request)
    }),

  cancelRemainingPurchaseOrder: (entityId: string, id: string, request: PurchaseOrderCommandRequest): Promise<number> =>
    httpClient<number>(entityPath(entityId, `/purchase-orders/${encodeURIComponent(id)}/cancel-remaining`), {
      method: "POST",
      body: JSON.stringify(request)
    }),

  closePurchaseOrder: (entityId: string, id: string, request: PurchaseOrderCommandRequest): Promise<number> =>
    httpClient<number>(entityPath(entityId, `/purchase-orders/${encodeURIComponent(id)}/close`), {
      method: "POST",
      body: JSON.stringify(request)
    }),

  closeShortPurchaseOrder: (entityId: string, id: string, request: PurchaseOrderCommandRequest): Promise<number> =>
    httpClient<number>(entityPath(entityId, `/purchase-orders/${encodeURIComponent(id)}/close-short`), {
      method: "POST",
      body: JSON.stringify(request)
    }),

  receivePurchaseOrder: (entityId: string, id: string, request: ReceivePurchaseOrderRequest): Promise<PurchaseReceiptResult> =>
    httpClient<PurchaseReceiptResult>(entityPath(entityId, `/purchase-orders/${encodeURIComponent(id)}/receive`), {
      method: "POST",
      body: JSON.stringify(request)
    }),

  createSupplierInvoice: (entityId: string, id: string, request: CreateSupplierInvoiceRequest): Promise<string> =>
    httpClient<string>(entityPath(entityId, `/purchase-orders/${encodeURIComponent(id)}/create-supplier-invoice`), {
      method: "POST",
      body: JSON.stringify(request)
    }),

  approveAndBill: (entityId: string, id: string, request: ApproveAndBillRequest): Promise<string> =>
    httpClient<string>(entityPath(entityId, `/purchase-orders/${encodeURIComponent(id)}/approve-and-bill`), {
      method: "POST",
      body: JSON.stringify(request)
    }),

  receiveAndBill: (entityId: string, id: string, request: ReceiveAndBillRequest): Promise<string> =>
    httpClient<string>(entityPath(entityId, `/purchase-orders/${encodeURIComponent(id)}/receive-and-bill`), {
      method: "POST",
      body: JSON.stringify(request)
    }),

  matchPurchaseOrder: (entityId: string, id: string, request: MatchPurchaseOrderRequest): Promise<PurchaseMatchView> =>
    httpClient<PurchaseMatchView>(entityPath(entityId, `/purchase-orders/${encodeURIComponent(id)}/match`), {
      method: "POST",
      body: JSON.stringify(request)
    }),

  getSupplierProfile: (entityId: string, supplierId: string): Promise<SupplierPurchaseProfileView | null> =>
    httpClient<SupplierPurchaseProfileView | null>(entityPath(entityId, `/suppliers/${encodeURIComponent(supplierId)}/profile`)),

  saveSupplierProfile: (entityId: string, supplierId: string, request: SupplierPurchaseProfileRequest): Promise<number> =>
    httpClient<number>(entityPath(entityId, `/suppliers/${encodeURIComponent(supplierId)}/profile`), {
      method: "PUT",
      body: JSON.stringify(request)
    }),

  getSettings: (entityId: string): Promise<PurchaseSettingsView> =>
    httpClient<PurchaseSettingsView>(entityPath(entityId, "/settings")),

  saveSettings: (entityId: string, request: PurchaseSettingsRequest): Promise<PurchaseSettingsView> =>
    httpClient<PurchaseSettingsView>(entityPath(entityId, "/settings"), {
      method: "PUT",
      body: JSON.stringify(request)
    }),

  createReturn: (entityId: string, orderId: string, request: CreateSupplierReturnRequest): Promise<string> =>
    httpClient<string>(entityPath(entityId, `/purchase-orders/${encodeURIComponent(orderId)}/returns`), {
      method: "POST",
      body: JSON.stringify(request)
    }),

  getReturn: (entityId: string, id: string): Promise<SupplierReturnView | null> =>
    httpClient<SupplierReturnView | null>(entityPath(entityId, `/returns/${encodeURIComponent(id)}`)),

  approveReturn: (entityId: string, id: string, request: PurchaseOrderCommandRequest): Promise<number> =>
    httpClient<number>(entityPath(entityId, `/returns/${encodeURIComponent(id)}/approve`), {
      method: "POST",
      body: JSON.stringify(request)
    }),

  executeReturn: (entityId: string, id: string): Promise<SupplierReturnView> =>
    httpClient<SupplierReturnView>(entityPath(entityId, `/returns/${encodeURIComponent(id)}/execute`), {
      method: "POST"
    })
};
