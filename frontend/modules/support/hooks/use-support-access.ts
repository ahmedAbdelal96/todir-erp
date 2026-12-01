import { useOutletContext } from "react-router-dom";
import type { WorkspaceOutletContext } from "../../../app/router/route-contract.ts";
import { hasPermissionInAccess, isModuleOperational } from "../../../core/runtime/effective-access.ts";

export function useSupportAccess() {
  const ctx = useOutletContext<WorkspaceOutletContext | undefined>();
  const access = ctx?.effectiveAccess;
  const status = access?.moduleStatuses?.support;
  const isReadOnly = status === "ReadOnly" || status === "WindDown";
  const isOperational = access ? isModuleOperational(access, "support", false) : false;

  const can = (perm: string, isMutation = false): boolean => {
    if (!access) return false;
    if (isMutation && isReadOnly) return false;
    if (!isOperational && !isReadOnly) return false;
    if (access.isSuper) return true;
    return hasPermissionInAccess(access, perm);
  };

  return {
    legalEntityId: ctx?.legalEntityId ?? ctx?.legalEntities?.[0]?.id ?? "",
    legalEntities: ctx?.legalEntities ?? [],
    tenantId: ctx?.tenantId ?? "",
    userId: ctx?.userId ?? "",
    isReadOnly,
    canRead: can("support.case.read"),
    canCreate: can("support.case.create", true),
    canEdit: can("support.case.edit", true),
    canAssign: can("support.case.assign", true),
    canReply: can("support.case.reply", true),
    canInternalNote: can("support.case.internal_note", true),
    canResolve: can("support.case.resolve", true),
    canClose: can("support.case.close", true),
    canManageSettings: can("support.settings.manage", true),
    canReadAnalytics: can("support.analytics.read"),
    canReadReports: can("support.reports.read"),
    canImport: can("support.import", true),
    canMonitorSla: can("support.sla.monitor", true),
    canOverrideSla: can("support.sla.override", true),
    canManagePrivacy: can("support.privacy.manage", true)
  };
}
