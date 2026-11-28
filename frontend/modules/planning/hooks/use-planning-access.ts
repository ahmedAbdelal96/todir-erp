import { useOutletContext } from "react-router-dom";
import type { WorkspaceOutletContext } from "../../../app/router/route-contract.ts";
import {
  canPerformAction,
  isModuleReadOnly,
  isPermissionEffective,
  isModuleOperational
} from "../../../core/runtime/effective-access.ts";

export interface PlanningAccess {
  readonly isReady: boolean;
  readonly isEntitled: boolean;
  readonly isReadOnly: boolean;
  readonly canReadCycles: boolean;
  readonly canManageCycles: boolean;
  readonly canReadModels: boolean;
  readonly canManageModels: boolean;
  readonly canReadVersions: boolean;
  readonly canEditVersions: boolean;
  readonly canSubmitVersions: boolean;
  readonly canApproveVersions: boolean;
  readonly canPublishVersions: boolean;
  readonly canCreateScenarios: boolean;
  readonly canShareScenarios: boolean;
  readonly canManageAssumptions: boolean;
  readonly canReadBudget: boolean;
  readonly canManageBudget: boolean;
  readonly canReviseBudget: boolean;
  readonly canTransferBudget: boolean;
  readonly canApproveTransfer: boolean;
  readonly canReadBudgetControl: boolean;
  readonly canRequestOverride: boolean;
  readonly canApproveOverride: boolean;
  readonly canReadWorkforce: boolean;
  readonly canReadSensitiveWorkforce: boolean;
  readonly canReadCapex: boolean;
  readonly canManageCapex: boolean;
  readonly canReadVariance: boolean;
  readonly canRefreshActuals: boolean;
  readonly canExport: boolean;
  readonly canReadAudit: boolean;
  readonly can: (permission: string, isMutation?: boolean) => boolean;
}

export function usePlanningAccess(): PlanningAccess {
  let outletCtx: WorkspaceOutletContext | undefined;
  try {
    outletCtx = useOutletContext<WorkspaceOutletContext | undefined>();
  } catch {
    // rendered outside router context
  }

  const effectiveAccess = outletCtx?.effectiveAccess;

  // Fail-closed: deny all access if effectiveAccess projection is missing or unresolved
  if (!effectiveAccess) {
    const denyAll = () => false;
    return {
      isReady: false,
      isEntitled: false,
      isReadOnly: false,
      canReadCycles: false,
      canManageCycles: false,
      canReadModels: false,
      canManageModels: false,
      canReadVersions: false,
      canEditVersions: false,
      canSubmitVersions: false,
      canApproveVersions: false,
      canPublishVersions: false,
      canCreateScenarios: false,
      canShareScenarios: false,
      canManageAssumptions: false,
      canReadBudget: false,
      canManageBudget: false,
      canReviseBudget: false,
      canTransferBudget: false,
      canApproveTransfer: false,
      canReadBudgetControl: false,
      canRequestOverride: false,
      canApproveOverride: false,
      canReadWorkforce: false,
      canReadSensitiveWorkforce: false,
      canReadCapex: false,
      canManageCapex: false,
      canReadVariance: false,
      canRefreshActuals: false,
      canExport: false,
      canReadAudit: false,
      can: denyAll
    };
  }

  const isEntitled = isModuleOperational(effectiveAccess, "planning", true);
  if (!isEntitled) {
    const denyAll = () => false;
    return {
      isReady: true,
      isEntitled: false,
      isReadOnly: false,
      canReadCycles: false,
      canManageCycles: false,
      canReadModels: false,
      canManageModels: false,
      canReadVersions: false,
      canEditVersions: false,
      canSubmitVersions: false,
      canApproveVersions: false,
      canPublishVersions: false,
      canCreateScenarios: false,
      canShareScenarios: false,
      canManageAssumptions: false,
      canReadBudget: false,
      canManageBudget: false,
      canReviseBudget: false,
      canTransferBudget: false,
      canApproveTransfer: false,
      canReadBudgetControl: false,
      canRequestOverride: false,
      canApproveOverride: false,
      canReadWorkforce: false,
      canReadSensitiveWorkforce: false,
      canReadCapex: false,
      canManageCapex: false,
      canReadVariance: false,
      canRefreshActuals: false,
      canExport: false,
      canReadAudit: false,
      can: denyAll
    };
  }

  const isReadOnly = isModuleReadOnly(effectiveAccess, "planning");

  const can = (permission: string, isMutation = false): boolean => {
    if (isMutation) {
      return canPerformAction(effectiveAccess, permission, "planning");
    }
    return isPermissionEffective(effectiveAccess, permission, true);
  };

  return {
    isReady: true,
    isEntitled: true,
    isReadOnly,
    canReadCycles: can("planning.cycles.read", false),
    canManageCycles: can("planning.cycles.manage", true),
    canReadModels: can("planning.models.read", false),
    canManageModels: can("planning.models.manage", true),
    canReadVersions: can("planning.versions.read", false),
    canEditVersions: can("planning.versions.edit", true),
    canSubmitVersions: can("planning.versions.submit", true),
    canApproveVersions: can("planning.versions.approve", true),
    canPublishVersions: can("planning.versions.publish", true),
    canCreateScenarios: can("planning.scenarios.create", true),
    canShareScenarios: can("planning.scenarios.share", true),
    canManageAssumptions: can("planning.assumptions.manage", true),
    canReadBudget: can("planning.budget.read", false),
    canManageBudget: can("planning.budget.manage", true),
    canReviseBudget: can("planning.budget.revision", true),
    canTransferBudget: can("planning.budget.transfer", true),
    canApproveTransfer: can("planning.budget.transfer.approve", true),
    canReadBudgetControl: can("planning.budget_control.read", false),
    canRequestOverride: can("planning.budget_control.override", true),
    canApproveOverride: can("planning.budget_control.override.approve", true),
    canReadWorkforce: can("planning.workforce.read", false),
    canReadSensitiveWorkforce: can("planning.workforce.sensitive.read", false),
    canReadCapex: can("planning.capex.read", false),
    canManageCapex: can("planning.capex.manage", true),
    canReadVariance: can("planning.variance.read", false),
    canRefreshActuals: can("planning.actuals.refresh", true),
    canExport: can("planning.export", false),
    canReadAudit: can("planning.audit.read", false),
    can
  };
}
