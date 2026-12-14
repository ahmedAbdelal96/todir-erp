import { useQuery, useMutation, useQueryClient, useInfiniteQuery } from "@tanstack/react-query";
import { useOptionalPermissions, useLegalEntityContext } from "../../../core/runtime/runtime-provider.tsx";
import { PermissionSet } from "../../../core/runtime/permissions.ts";
import { isPermissionEffective, canPerformAction } from "../../../core/runtime/effective-access.ts";
import type { WorkspaceOutletContext } from "../../../app/router/route-contract.ts";
import { useOutletContext } from "react-router-dom";
import { loadSessionContext } from "../../../core/api/auth-service.ts";
import { inventoryApi } from "../services/inventory-api.ts";
import { getLocalDateInputValue } from "../../../components/formatting/date-formatter.ts";
import type {
  AdjustStockRequest,
  ChangeStockStatusRequest,
  ChangeWarehouseStatusRequest,
  ConfigureWarehousePickingRequest,
  ConfigureWarehousePutawayRequest,
  ConfirmStockMovementRequest,
  CreateOpeningStockBatchRequest,
  CorrectOpeningStockBatchLineRequest,
  CreateAdjustmentRequest,
  CreateInventoryProfileRequest,
  CreateLocationRequest,
  CreateLotRequest,
  CreatePhysicalCountRequest,
  CreateSerialRequest,
  CreateTransferDocumentRequest,
  CreateTransferRequest,
  CreateWarehouseRequest,
  EnterCountLineRequest,
  EnterCountLinesBatchRequest,
  EnterPhysicalCountScanRequest,
  IssueStockBatchRequest,
  ReceiveStockBatchRequest,
  ResolveInventoryScanRequest,
  AddCountLineRequest,
  MoveLocationRequest,
  ReceiveTransferRequest,
  ReserveStockRequest,
  ReverseInventoryOperationRequest,
  UpdateInventoryPolicyRequest
} from "../types.ts";

export interface InventoryScopeOptions {
  readonly legalEntityId?: string | undefined;
}

export function useInventoryScope(options?: InventoryScopeOptions) {
  let contextEntityId: string | undefined;
  let baseCurrencyCode: string | undefined;
  let timeZone: string | undefined;
  try {
    const context = useLegalEntityContext();
    contextEntityId = context?.legalEntityId;
    baseCurrencyCode = context?.baseCurrencyCode;
  } catch {
    // Rendered outside RuntimeProvider
  }
  try {
    const outletContext = useOutletContext<WorkspaceOutletContext | undefined>();
    timeZone = outletContext?.legalEntityTimeZone
      ?? outletContext?.legalEntities?.find(item => item.id === (options?.legalEntityId ?? outletContext.legalEntityId))?.timeZone;
  } catch {
    // Non-routed consumers fall back to the browser's local calendar date.
  }
  const legalEntityId = options?.legalEntityId ?? contextEntityId ?? "";
  const today = getLocalDateInputValue(new Date(), timeZone);
  return {
    legalEntityId,
    baseCurrencyCode,
    today
  };
}

export function useInventoryPermissions() {
  let effectiveAccess: import("../../../core/runtime/effective-access.ts").EffectiveAccess | undefined;
  try {
    const outletCtx = useOutletContext<WorkspaceOutletContext | undefined>();
    effectiveAccess = outletCtx?.effectiveAccess;
  } catch {
    // outside Router context
  }

  const permissions = useOptionalPermissions();
  const sessionQuery = useQuery({
    queryKey: ["session", "context"],
    queryFn: loadSessionContext,
    staleTime: 60_000
  });

  const sessionPerms = (sessionQuery.data as { permissions?: readonly string[] } | undefined)?.permissions;
  const permSet = permissions ?? (sessionPerms ? new PermissionSet(sessionPerms) : undefined);

  if (effectiveAccess) {
    return {
      canReadStock: isPermissionEffective(effectiveAccess, "inventory.stock.read", true),
      canReadHistory: isPermissionEffective(effectiveAccess, "inventory.history.read", true),
      canReadCost: isPermissionEffective(effectiveAccess, "inventory.cost.read", true),
      canManageValuation: canPerformAction(effectiveAccess, "inventory.revaluation.manage", "inventory"),
      canCreateValueCorrection: canPerformAction(effectiveAccess, "inventory.revaluation.create", "inventory"),
      canApproveValueCorrection: canPerformAction(effectiveAccess, "inventory.revaluation.approve", "inventory"),
      canReadValuation: isPermissionEffective(effectiveAccess, "inventory.valuation.read", true),
      canReadReconciliation: isPermissionEffective(effectiveAccess, "inventory.reconciliation.read", true),
      canConfirmReceipt: canPerformAction(effectiveAccess, "inventory.receipt.confirm", "inventory"),
      canConfirmIssue: canPerformAction(effectiveAccess, "inventory.issue.confirm", "inventory"),
      canCreateTransfer: canPerformAction(effectiveAccess, "inventory.transfer.create", "inventory"),
      canShipTransfer: canPerformAction(effectiveAccess, "inventory.transfer.ship", "inventory"),
      canReceiveTransfer: canPerformAction(effectiveAccess, "inventory.transfer.receive", "inventory"),
      canCreateReservation: canPerformAction(effectiveAccess, "inventory.reservation.create", "inventory"),
      canReleaseReservation: canPerformAction(effectiveAccess, "inventory.reservation.release", "inventory"),
      canCreateCount: canPerformAction(effectiveAccess, "inventory.count.create", "inventory"),
      canEnterCount: canPerformAction(effectiveAccess, "inventory.count.enter", "inventory"),
      canApproveCount: canPerformAction(effectiveAccess, "inventory.count.approve", "inventory"),
      canPostCount: canPerformAction(effectiveAccess, "inventory.count.post", "inventory"),
      canCreateAdjustment: canPerformAction(effectiveAccess, "inventory.adjustment.create", "inventory"),
      canApproveAdjustment: canPerformAction(effectiveAccess, "inventory.adjustment.approve", "inventory"),
      canPostAdjustment: canPerformAction(effectiveAccess, "inventory.adjustment.post", "inventory"),
      canManageWarehouses: canPerformAction(effectiveAccess, "inventory.warehouse.manage", "inventory"),
      canManageLocations: canPerformAction(effectiveAccess, "inventory.location.manage", "inventory"),
      canManageProfiles: canPerformAction(effectiveAccess, "inventory.profile.manage", "inventory"),
      canManagePolicy: canPerformAction(effectiveAccess, "inventory.policy.manage", "inventory"),
      canManageTraceability: canPerformAction(effectiveAccess, "inventory.traceability.manage", "inventory"),
      canPostOpening: canPerformAction(effectiveAccess, "inventory.opening.post", "inventory"),
      canManageOpening: canPerformAction(effectiveAccess, "inventory.opening.manage", "inventory"),
      canChangeStockStatus: canPerformAction(effectiveAccess, "inventory.stock.status.change", "inventory"),
      canReverseOperation: canPerformAction(effectiveAccess, "inventory.operation.reverse", "inventory"),
      canOverrideNegative: canPerformAction(effectiveAccess, "inventory.stock.negative.override", "inventory")
    };
  }

  return {
    canReadStock: permSet?.hasPermission("inventory.stock.read") ?? false,
    canReadHistory: permSet?.hasPermission("inventory.history.read") ?? false,
    canReadCost: permSet?.hasPermission("inventory.cost.read") ?? false,
    canManageValuation: permSet?.hasPermission("inventory.revaluation.manage") ?? false,
    canCreateValueCorrection: permSet?.hasPermission("inventory.revaluation.create") ?? false,
    canApproveValueCorrection: permSet?.hasPermission("inventory.revaluation.approve") ?? false,
    canReadValuation: permSet?.hasPermission("inventory.valuation.read") ?? false,
    canReadReconciliation: permSet?.hasPermission("inventory.reconciliation.read") ?? false,
    canConfirmReceipt: permSet?.hasPermission("inventory.receipt.confirm") ?? false,
    canConfirmIssue: permSet?.hasPermission("inventory.issue.confirm") ?? false,
    canCreateTransfer: permSet?.hasPermission("inventory.transfer.create") ?? false,
    canShipTransfer: permSet?.hasPermission("inventory.transfer.ship") ?? false,
    canReceiveTransfer: permSet?.hasPermission("inventory.transfer.receive") ?? false,
    canCreateReservation: permSet?.hasPermission("inventory.reservation.create") ?? false,
    canReleaseReservation: permSet?.hasPermission("inventory.reservation.release") ?? false,
    canCreateCount: permSet?.hasPermission("inventory.count.create") ?? false,
    canEnterCount: permSet?.hasPermission("inventory.count.enter") ?? false,
    canApproveCount: permSet?.hasPermission("inventory.count.approve") ?? false,
    canPostCount: permSet?.hasPermission("inventory.count.post") ?? false,
    canCreateAdjustment: permSet?.hasPermission("inventory.adjustment.create") ?? false,
    canApproveAdjustment: permSet?.hasPermission("inventory.adjustment.approve") ?? false,
    canPostAdjustment: permSet?.hasPermission("inventory.adjustment.post") ?? false,
    canManageWarehouses: permSet?.hasPermission("inventory.warehouse.manage") ?? false,
    canManageLocations: permSet?.hasPermission("inventory.location.manage") ?? false,
    canManageProfiles: permSet?.hasPermission("inventory.profile.manage") ?? false,
    canManagePolicy: permSet?.hasPermission("inventory.policy.manage") ?? false,
    canManageTraceability: permSet?.hasPermission("inventory.traceability.manage") ?? false,
    canPostOpening: permSet?.hasPermission("inventory.opening.post") ?? false,
    canManageOpening: permSet?.hasPermission("inventory.opening.manage") ?? false,
    canChangeStockStatus: permSet?.hasPermission("inventory.stock.status.change") ?? false,
    canReverseOperation: permSet?.hasPermission("inventory.operation.reverse") ?? false,
    canOverrideNegative: permSet ? permSet.hasPermission("inventory.stock.negative.override") : false
  };
}

export function useWarehouses(legalEntityId: string) {
  return useQuery({
    queryKey: ["inventory", legalEntityId, "warehouses"],
    queryFn: () => inventoryApi.listWarehouses(legalEntityId),
    staleTime: 30_000
  });
}

export function useInventoryLots(legalEntityId: string, enabled = true) {
  return useQuery({
    queryKey: ["inventory", legalEntityId, "lots"],
    queryFn: () => inventoryApi.listLots(legalEntityId),
    enabled: Boolean(legalEntityId) && enabled,
    staleTime: 10_000
  });
}

export function useInventoryProfile(legalEntityId: string, productVariantId: string, warehouseId: string) {
  return useQuery({
    queryKey: ["inventory", legalEntityId, "profile", productVariantId, warehouseId],
    queryFn: () => inventoryApi.getProfile(legalEntityId, productVariantId, warehouseId),
    enabled: Boolean(legalEntityId && productVariantId && warehouseId),
    staleTime: 30_000
  });
}

export function useReceiptTraceabilityOptions(legalEntityId: string, productVariantId: string, warehouseId: string, enabled: boolean) {
  return useQuery({
    queryKey: ["inventory", legalEntityId, "receipt-traceability", productVariantId, warehouseId],
    queryFn: () => inventoryApi.getReceiptTraceabilityOptions(legalEntityId, productVariantId, warehouseId),
    enabled: Boolean(legalEntityId && productVariantId && warehouseId && enabled),
    staleTime: 10_000
  });
}

export function useInventorySerials(legalEntityId: string, enabled = true) {
  return useQuery({
    queryKey: ["inventory", legalEntityId, "serials"],
    queryFn: () => inventoryApi.listSerials(legalEntityId),
    enabled: Boolean(legalEntityId) && enabled,
    staleTime: 10_000
  });
}

export function useInventoryTransfers(legalEntityId: string) {
  return useQuery({
    queryKey: ["inventory", legalEntityId, "transfers"],
    queryFn: () => inventoryApi.listTransfers(legalEntityId),
    staleTime: 10_000
  });
}

export function useInventoryReservations(legalEntityId: string) {
  return useQuery({
    queryKey: ["inventory", legalEntityId, "reservations"],
    queryFn: () => inventoryApi.listReservations(legalEntityId),
    staleTime: 10_000
  });
}

export function useInventoryAdjustmentRequests(legalEntityId: string) {
  return useQuery({
    queryKey: ["inventory", legalEntityId, "adjustments"],
    queryFn: () => inventoryApi.listAdjustmentRequests(legalEntityId),
    staleTime: 10_000
  });
}

export function useLocations(legalEntityId: string, warehouseId?: string) {
  return useQuery({
    queryKey: ["inventory", legalEntityId, "warehouses", warehouseId, "locations"],
    queryFn: () => warehouseId ? inventoryApi.listLocations(legalEntityId, warehouseId) : Promise.resolve([]),
    enabled: Boolean(warehouseId),
    staleTime: 30_000
  });
}

export function useInventoryPolicy(legalEntityId: string, enabled = true) {
  return useQuery({
    queryKey: ["inventory", legalEntityId, "policy"],
    queryFn: () => inventoryApi.getPolicy(legalEntityId),
    enabled: enabled && Boolean(legalEntityId),
    staleTime: 60_000
  });
}

export function useNegativeStockConditions(legalEntityId: string) {
  return useQuery({
    queryKey: ["inventory", legalEntityId, "negative-stock-conditions"],
    queryFn: () => inventoryApi.getNegativeStockConditions(legalEntityId),
    staleTime: 30_000
  });
}

export function useStockBalances(
  legalEntityId: string,
  params?: { productVariantId?: string; warehouseId?: string; limit?: number },
  enabled = true
) {
  return useQuery({
    queryKey: ["inventory", legalEntityId, "balances", params?.productVariantId, params?.warehouseId, params?.limit],
    queryFn: () => inventoryApi.getBalances(legalEntityId, params),
    enabled,
    staleTime: 10_000
  });
}

export function useStockBalanceSummary(legalEntityId: string, warehouseId?: string) {
  return useQuery({
    queryKey: ["inventory", legalEntityId, "balances-summary", warehouseId],
    queryFn: () => inventoryApi.getBalanceSummary(legalEntityId, warehouseId),
    staleTime: 10_000
  });
}

export function useStockBalancesPage(
  legalEntityId: string,
  params: { productVariantId?: string; warehouseId?: string; cursor?: string },
  enabled = true
) {
  return useQuery({
    queryKey: ["inventory", legalEntityId, "balances", "page", params.productVariantId, params.warehouseId, params.cursor],
    queryFn: () => inventoryApi.getBalancesPage(legalEntityId, { ...params, limit: 100 }),
    enabled: Boolean(legalEntityId) && enabled,
    staleTime: 10_000
  });
}

export function useCompleteProductBalances(legalEntityId: string, productVariantId?: string, warehouseId?: string, enabled = true) {
  return useQuery({
    queryKey: ["inventory", legalEntityId, "balances", "complete-product", productVariantId, warehouseId],
    queryFn: () => inventoryApi.getAllBalancesForProduct(legalEntityId, { productVariantId: productVariantId!, ...(warehouseId ? { warehouseId } : {}) }),
    enabled: Boolean(legalEntityId && productVariantId) && enabled,
    staleTime: 10_000
  });
}

export function useMovementHistory(
  legalEntityId: string,
  params?: {
    productVariantId?: string;
    warehouseId?: string;
    locationId?: string;
    lotId?: string;
    serialId?: string;
    sourceDocumentId?: string;
    movementType?: string;
    beforeEffectiveAt?: string;
    beforeSequence?: number;
    beforeId?: string;
    limit?: number;
  }
) {
  return useQuery({
    queryKey: ["inventory", legalEntityId, "history", params],
    queryFn: () => inventoryApi.getHistory(legalEntityId, params),
    staleTime: 10_000
  });
}

export function useTraceabilityMovementHistory(
  legalEntityId: string,
  identity: { readonly lotId: string } | { readonly serialId: string }
) {
  return useInfiniteQuery({
    queryKey: ["inventory", legalEntityId, "traceability-history", identity, 25],
    initialPageParam: null as { beforeEffectiveAt: string; beforeSequence: number; beforeId: string } | null,
    queryFn: ({ pageParam }) => inventoryApi.getHistory(legalEntityId, {
      ...identity,
      ...(pageParam ?? {}),
      limit: 25
    }),
    getNextPageParam: (page) => {
      if (!page.hasMore) return undefined;
      const last = page.items.at(-1);
      return last ? {
        beforeEffectiveAt: last.effectiveAt,
        beforeSequence: last.sequence,
        beforeId: last.id
      } : undefined;
    },
    enabled: Boolean(legalEntityId),
    staleTime: 10_000
  });
}

export function useStockAsOf(
  legalEntityId: string,
  asOf: string,
  params?: { productVariantId?: string; warehouseId?: string; limit?: number },
  enabled = true
) {
  return useQuery({
    queryKey: ["inventory", legalEntityId, "stock-as-of", asOf, params?.productVariantId, params?.warehouseId],
    queryFn: () => inventoryApi.getStockAsOf(legalEntityId, asOf, params),
    enabled: Boolean(asOf) && enabled,
    staleTime: 60_000
  });
}

export function useProductLocator(legalEntityId: string, productVariantId?: string) {
  return useQuery({
    queryKey: ["inventory", legalEntityId, "locator", productVariantId],
    queryFn: () => productVariantId ? inventoryApi.locateProduct(legalEntityId, productVariantId) : Promise.resolve([]),
    enabled: Boolean(productVariantId),
    staleTime: 10_000
  });
}

export function usePutawaySuggestion(legalEntityId: string, productVariantId?: string, warehouseId?: string) {
  return useQuery({
    queryKey: ["inventory", legalEntityId, "putaway", productVariantId, warehouseId],
    queryFn: () => productVariantId ? inventoryApi.suggestPutaway(legalEntityId, productVariantId, warehouseId) : Promise.resolve(null),
    enabled: Boolean(productVariantId),
    staleTime: 15_000
  });
}

export function usePickingSuggestions(legalEntityId: string, productVariantId?: string, warehouseId?: string) {
  return useQuery({
    queryKey: ["inventory", legalEntityId, "picking", productVariantId, warehouseId],
    queryFn: () => productVariantId ? inventoryApi.suggestPicking(legalEntityId, productVariantId, warehouseId) : Promise.resolve([]),
    enabled: Boolean(productVariantId),
    staleTime: 15_000
  });
}

export function usePhysicalCountLines(legalEntityId: string, countId?: string, params?: { page?: number; pageSize?: number; search?: string }) {
  return useQuery({
    queryKey: ["inventory", legalEntityId, "counts", countId, "lines", params],
    queryFn: () => countId ? inventoryApi.getPhysicalCountLines(legalEntityId, countId, params) : Promise.resolve({ items: [], totalCount: 0, page: params?.page ?? 1, pageSize: params?.pageSize ?? 50 }),
    enabled: Boolean(countId),
    staleTime: 10_000
  });
}

export function usePhysicalCounts(legalEntityId: string, params?: { warehouseId?: string; status?: string; page?: number; pageSize?: number }) {
  return useQuery({
    queryKey: ["inventory", legalEntityId, "counts", "list", params],
    queryFn: () => inventoryApi.listPhysicalCounts(legalEntityId, params),
    staleTime: 10_000
  });
}

export function useValuation(legalEntityId: string, productVariantId?: string, asOfDate?: string, canReadCost = true) {
  return useQuery({
    queryKey: ["inventory", legalEntityId, "valuation", productVariantId, asOfDate],
    queryFn: () => (productVariantId && asOfDate) ? inventoryApi.getValuation(legalEntityId, productVariantId, asOfDate) : Promise.resolve(null),
    enabled: Boolean(productVariantId && asOfDate && canReadCost),
    staleTime: 60_000
  });
}

export function useReconciliation(legalEntityId: string, asOfDate?: string, canReadCost = true) {
  return useQuery({
    queryKey: ["inventory", legalEntityId, "reconciliation", asOfDate],
    queryFn: () => asOfDate ? inventoryApi.getReconciliation(legalEntityId, asOfDate) : Promise.resolve(null),
    enabled: Boolean(asOfDate && canReadCost),
    staleTime: 60_000
  });
}

export function useInventoryValueCorrections(legalEntityId: string, enabled: boolean) {
  return useQuery({
    queryKey: ["inventory", legalEntityId, "value-corrections"],
    queryFn: () => inventoryApi.listValueCorrections(legalEntityId),
    enabled: Boolean(legalEntityId && enabled),
    staleTime: 10_000
  });
}

// Mutations
export function useInventoryMutations(legalEntityId: string) {
  const queryClient = useQueryClient();

  const invalidateStock = () => {
    queryClient.invalidateQueries({ queryKey: ["inventory", legalEntityId, "balances"] });
    queryClient.invalidateQueries({ queryKey: ["inventory", legalEntityId, "balances-summary"] });
    queryClient.invalidateQueries({ queryKey: ["inventory", legalEntityId, "history"] });
    queryClient.invalidateQueries({ queryKey: ["inventory", legalEntityId, "locator"] });
    queryClient.invalidateQueries({ queryKey: ["inventory", legalEntityId, "negative-stock-conditions"] });
    queryClient.invalidateQueries({ queryKey: ["inventory", legalEntityId, "transfers"] });
    queryClient.invalidateQueries({ queryKey: ["inventory", legalEntityId, "reservations"] });
    queryClient.invalidateQueries({ queryKey: ["inventory", legalEntityId, "lots"] });
    queryClient.invalidateQueries({ queryKey: ["inventory", legalEntityId, "serials"] });
  };

  const createValueCorrection = useMutation({
    mutationFn: (request: import("../types.ts").CreateInventoryValueCorrectionRequest) => inventoryApi.createValueCorrection(legalEntityId, request),
    onSuccess: () => {
      queryClient.invalidateQueries({ queryKey: ["inventory", legalEntityId, "value-corrections"] });
      queryClient.invalidateQueries({ queryKey: ["inventory", legalEntityId, "valuation"] });
      queryClient.invalidateQueries({ queryKey: ["inventory", legalEntityId, "reconciliation"] });
    }
  });

  const approveValueCorrection = useMutation({
    mutationFn: (correctionId: string) => inventoryApi.approveValueCorrection(legalEntityId, correctionId),
    onSuccess: () => {
      queryClient.invalidateQueries({ queryKey: ["inventory", legalEntityId, "value-corrections"] });
      queryClient.invalidateQueries({ queryKey: ["inventory", legalEntityId, "valuation"] });
      queryClient.invalidateQueries({ queryKey: ["inventory", legalEntityId, "reconciliation"] });
    }
  });

  const receiveStock = useMutation({
    mutationFn: (request: ConfirmStockMovementRequest) => inventoryApi.receiveStock(legalEntityId, request),
    onSuccess: invalidateStock
  });

  const receiveStockBatch = useMutation({
    mutationFn: (request: ReceiveStockBatchRequest) => inventoryApi.receiveStockBatch(legalEntityId, request),
    onSuccess: invalidateStock
  });

  const issueStock = useMutation({
    mutationFn: (request: ConfirmStockMovementRequest) => inventoryApi.issueStock(legalEntityId, request),
    onSuccess: invalidateStock
  });

  const issueStockBatch = useMutation({
    mutationFn: (request: IssueStockBatchRequest) => inventoryApi.issueStockBatch(legalEntityId, request),
    onSuccess: invalidateStock
  });

  const postOpeningStock = useMutation({
    mutationFn: (request: ConfirmStockMovementRequest) => inventoryApi.postOpeningStock(legalEntityId, request),
    onSuccess: invalidateStock
  });

  const createOpeningStockBatch = useMutation({
    mutationFn: (request: CreateOpeningStockBatchRequest) => inventoryApi.createOpeningStockBatch(legalEntityId, request),
    onSuccess: invalidateStock
  });

  const correctOpeningStockBatchLine = useMutation({
    mutationFn: ({ batchId, lineId, request }: { batchId: string; lineId: string; request: CorrectOpeningStockBatchLineRequest }) =>
      inventoryApi.correctOpeningStockBatchLine(legalEntityId, batchId, lineId, request),
    onSuccess: invalidateStock
  });

  const validateOpeningStockBatch = useMutation({
    mutationFn: (batchId: string) => inventoryApi.validateOpeningStockBatch(legalEntityId, batchId)
  });

  const postOpeningStockBatch = useMutation({
    mutationFn: (batchId: string) => inventoryApi.postOpeningStockBatch(legalEntityId, batchId),
    onSuccess: invalidateStock
  });

  const changeStockStatus = useMutation({
    mutationFn: (request: ChangeStockStatusRequest) => inventoryApi.changeStockStatus(legalEntityId, request),
    onSuccess: invalidateStock
  });

  const adjustStock = useMutation({
    mutationFn: (request: AdjustStockRequest) => inventoryApi.adjustStock(legalEntityId, request),
    onSuccess: invalidateStock
  });

  const createAdjustmentRequest = useMutation({
    mutationFn: (request: CreateAdjustmentRequest) => inventoryApi.createAdjustmentRequest(legalEntityId, request),
    onSuccess: () => {
      queryClient.invalidateQueries({ queryKey: ["inventory", legalEntityId, "adjustments"] });
    }
  });

  const approveAdjustmentRequest = useMutation({
    mutationFn: (requestId: string) => inventoryApi.approveAdjustmentRequest(legalEntityId, requestId),
    onSuccess: () => {
      queryClient.invalidateQueries({ queryKey: ["inventory", legalEntityId, "adjustments"] });
    }
  });

  const postAdjustmentRequest = useMutation({
    mutationFn: (requestId: string) => inventoryApi.postAdjustmentRequest(legalEntityId, requestId),
    onSuccess: () => {
      invalidateStock();
      queryClient.invalidateQueries({ queryKey: ["inventory", legalEntityId, "adjustments"] });
    }
  });

  const reverseOperation = useMutation({
    mutationFn: (request: ReverseInventoryOperationRequest) => inventoryApi.reverseOperation(legalEntityId, request),
    onSuccess: invalidateStock
  });

  const createTransfer = useMutation({
    mutationFn: (request: CreateTransferRequest) => inventoryApi.createTransfer(legalEntityId, request),
    onSuccess: invalidateStock
  });

  const shipTransfer = useMutation({
    mutationFn: (transferId: string) => inventoryApi.shipTransfer(legalEntityId, transferId),
    onSuccess: invalidateStock
  });

  const receiveTransfer = useMutation({
    mutationFn: ({ transferId, request }: { transferId: string; request: ReceiveTransferRequest }) =>
      inventoryApi.receiveTransfer(legalEntityId, transferId, request),
    onSuccess: invalidateStock
  });

  const createTransferDocument = useMutation({
    mutationFn: (request: CreateTransferDocumentRequest) => inventoryApi.createTransferDocument(legalEntityId, request),
    onSuccess: invalidateStock
  });

  const shipTransferDocument = useMutation({
    mutationFn: (documentId: string) => inventoryApi.shipTransferDocument(legalEntityId, documentId),
    onSuccess: invalidateStock
  });

  const receiveTransferDocumentLine = useMutation({
    mutationFn: ({ documentId, lineId, request }: { documentId: string; lineId: string; request: ReceiveTransferRequest }) =>
      inventoryApi.receiveTransferDocumentLine(legalEntityId, documentId, lineId, request),
    onSuccess: invalidateStock
  });

  const reserveStock = useMutation({
    mutationFn: (request: ReserveStockRequest) => inventoryApi.reserveStock(legalEntityId, request),
    onSuccess: invalidateStock
  });

  const releaseReservation = useMutation({
    mutationFn: (reservationId: string) => inventoryApi.releaseReservation(legalEntityId, reservationId),
    onSuccess: invalidateStock
  });

  const cancelReservation = useMutation({
    mutationFn: (reservationId: string) => inventoryApi.cancelReservation(legalEntityId, reservationId),
    onSuccess: invalidateStock
  });

  const consumeReservation = useMutation({
    mutationFn: ({ reservationId, request }: { reservationId: string; request: ConfirmStockMovementRequest }) =>
      inventoryApi.consumeReservation(legalEntityId, reservationId, request),
    onSuccess: invalidateStock
  });

  const createWarehouse = useMutation({
    mutationFn: (request: CreateWarehouseRequest) => inventoryApi.createWarehouse(legalEntityId, request),
    onSuccess: () => {
      queryClient.invalidateQueries({ queryKey: ["inventory", legalEntityId, "warehouses"] });
    }
  });

  const changeWarehouseStatus = useMutation({
    mutationFn: ({ warehouseId, request }: { warehouseId: string; request: ChangeWarehouseStatusRequest }) =>
      inventoryApi.changeWarehouseStatus(legalEntityId, warehouseId, request),
    onSuccess: () => {
      queryClient.invalidateQueries({ queryKey: ["inventory", legalEntityId, "warehouses"] });
    }
  });

  const configureWarehousePicking = useMutation({
    mutationFn: ({ warehouseId, request }: { warehouseId: string; request: ConfigureWarehousePickingRequest }) =>
      inventoryApi.configureWarehousePicking(legalEntityId, warehouseId, request),
    onSuccess: () => {
      queryClient.invalidateQueries({ queryKey: ["inventory", legalEntityId, "warehouses"] });
    }
  });

  const configureWarehousePutaway = useMutation({
    mutationFn: ({ warehouseId, request }: { warehouseId: string; request: ConfigureWarehousePutawayRequest }) =>
      inventoryApi.configureWarehousePutaway(legalEntityId, warehouseId, request),
    onSuccess: () => {
      queryClient.invalidateQueries({ queryKey: ["inventory", legalEntityId, "warehouses"] });
    }
  });

  const createLocation = useMutation({
    mutationFn: (request: CreateLocationRequest) => inventoryApi.createLocation(legalEntityId, request),
    onSuccess: () => {
      queryClient.invalidateQueries({ queryKey: ["inventory", legalEntityId, "warehouses"] });
    }
  });

  const moveLocation = useMutation({
    mutationFn: ({ locationId, request }: { locationId: string; request: MoveLocationRequest }) =>
      inventoryApi.moveLocation(legalEntityId, locationId, request),
    onSuccess: () => {
      queryClient.invalidateQueries({ queryKey: ["inventory", legalEntityId, "warehouses"] });
    }
  });

  const archiveLocation = useMutation({
    mutationFn: (locationId: string) => inventoryApi.archiveLocation(legalEntityId, locationId),
    onSuccess: () => {
      queryClient.invalidateQueries({ queryKey: ["inventory", legalEntityId, "warehouses"] });
    }
  });

  const saveProfile = useMutation({
    mutationFn: ({ productVariantId, request }: { productVariantId: string; request: CreateInventoryProfileRequest }) =>
      inventoryApi.saveProfile(legalEntityId, productVariantId, request),
    onSuccess: invalidateStock
  });

  const updatePolicy = useMutation({
    mutationFn: (request: UpdateInventoryPolicyRequest) => inventoryApi.updatePolicy(legalEntityId, request),
    onSuccess: () => {
      queryClient.invalidateQueries({ queryKey: ["inventory", legalEntityId, "policy"] });
    }
  });

  const createLot = useMutation({
    mutationFn: (request: CreateLotRequest) => inventoryApi.createLot(legalEntityId, request),
    onSuccess: () => {
      queryClient.invalidateQueries({ queryKey: ["inventory", legalEntityId, "lots"] });
    }
  });

  const createSerial = useMutation({
    mutationFn: (request: CreateSerialRequest) => inventoryApi.createSerial(legalEntityId, request),
    onSuccess: () => {
      queryClient.invalidateQueries({ queryKey: ["inventory", legalEntityId, "serials"] });
    }
  });

  const createPhysicalCount = useMutation({
    mutationFn: (request: CreatePhysicalCountRequest) => inventoryApi.createPhysicalCount(legalEntityId, request),
    onSuccess: () => {
      queryClient.invalidateQueries({ queryKey: ["inventory", legalEntityId, "counts"] });
    }
  });

  const resolveScan = useMutation({
    mutationFn: (request: ResolveInventoryScanRequest) => inventoryApi.resolveScan(legalEntityId, request)
  });

  const enterPhysicalCountLine = useMutation({
    mutationFn: ({ countId, lineId, request }: { countId: string; lineId: string; request: EnterCountLineRequest }) =>
      inventoryApi.enterPhysicalCountLine(legalEntityId, countId, lineId, request),
    onSuccess: (_, variables) => {
      queryClient.invalidateQueries({ queryKey: ["inventory", legalEntityId, "counts", variables.countId, "lines"] });
    }
  });

  const enterPhysicalCountLinesBatch = useMutation({
    mutationFn: ({ countId, request }: { countId: string; request: EnterCountLinesBatchRequest }) =>
      inventoryApi.enterPhysicalCountLinesBatch(legalEntityId, countId, request),
    onSuccess: (_, variables) => {
      queryClient.invalidateQueries({ queryKey: ["inventory", legalEntityId, "counts", variables.countId] });
    }
  });

  const scanPhysicalCount = useMutation({
    mutationFn: ({ countId, request }: { countId: string; request: EnterPhysicalCountScanRequest }) =>
      inventoryApi.scanPhysicalCount(legalEntityId, countId, request),
    onSuccess: (_, variables) => {
      queryClient.invalidateQueries({ queryKey: ["inventory", legalEntityId, "counts", variables.countId] });
      queryClient.invalidateQueries({ queryKey: ["inventory", legalEntityId, "counts", variables.countId, "lines"] });
      invalidateStock();
    }
  });

  const submitPhysicalCount = useMutation({
    mutationFn: ({ countId }: { countId: string }) => inventoryApi.submitPhysicalCount(legalEntityId, countId),
    onSuccess: (_, variables) => {
      queryClient.invalidateQueries({ queryKey: ["inventory", legalEntityId, "counts"] });
      queryClient.invalidateQueries({ queryKey: ["inventory", legalEntityId, "counts", variables.countId] });
    }
  });

  const approvePhysicalCount = useMutation({
    mutationFn: ({ countId }: { countId: string }) => inventoryApi.approvePhysicalCount(legalEntityId, countId),
    onSuccess: (_, variables) => {
      queryClient.invalidateQueries({ queryKey: ["inventory", legalEntityId, "counts"] });
      queryClient.invalidateQueries({ queryKey: ["inventory", legalEntityId, "counts", variables.countId] });
    }
  });

  const addPhysicalCountLine = useMutation({
    mutationFn: ({ countId, request }: { countId: string; request: AddCountLineRequest }) =>
      inventoryApi.addPhysicalCountLine(legalEntityId, countId, request),
    onSuccess: (_, variables) => {
      queryClient.invalidateQueries({ queryKey: ["inventory", legalEntityId, "counts", variables.countId, "lines"] });
    }
  });

  const postPhysicalCount = useMutation({
    mutationFn: ({ countId, idempotencyKey }: { countId: string; idempotencyKey?: string }) =>
      inventoryApi.postPhysicalCount(legalEntityId, countId, idempotencyKey),
    onSuccess: () => {
      invalidateStock();
      queryClient.invalidateQueries({ queryKey: ["inventory", legalEntityId, "counts"] });
    }
  });

  return {
    createValueCorrection,
    approveValueCorrection,
    receiveStock,
    receiveStockBatch,
    issueStock,
    issueStockBatch,
    postOpeningStock,
    createOpeningStockBatch,
    correctOpeningStockBatchLine,
    validateOpeningStockBatch,
    postOpeningStockBatch,
    changeStockStatus,
    adjustStock,
    createAdjustmentRequest,
    approveAdjustmentRequest,
    postAdjustmentRequest,
    reverseOperation,
    createTransfer,
    shipTransfer,
    receiveTransfer,
    createTransferDocument,
    shipTransferDocument,
    receiveTransferDocumentLine,
    reserveStock,
    releaseReservation,
    cancelReservation,
    consumeReservation,
    createWarehouse,
    changeWarehouseStatus,
    configureWarehousePicking,
    configureWarehousePutaway,
    createLocation,
    moveLocation,
    archiveLocation,
    saveProfile,
    updatePolicy,
    createLot,
    createSerial,
    createPhysicalCount,
    resolveScan,
    enterPhysicalCountLine,
    enterPhysicalCountLinesBatch,
    scanPhysicalCount,
    submitPhysicalCount,
    approvePhysicalCount,
    addPhysicalCountLine,
    postPhysicalCount
  };
}
