import type { NavigateFunction } from "react-router-dom";
import type { TFunction } from "i18next";
import type { CommandItem } from "../../components/primitives/command-palette.tsx";
import type { ModuleNavigationRegistration } from "../router/route-contract.ts";
import type { EffectiveAccess } from "../../core/runtime/effective-access.ts";
import { hasPermissionInAccess, isModuleOperational } from "../../core/runtime/effective-access.ts";
import { isDestinationPermitted, isModulePermitted } from "../router/destination-registry.ts";

export function getAuthorizedRecordSearchModules(
  modules: readonly ModuleNavigationRegistration[],
  access: EffectiveAccess | undefined
): ModuleNavigationRegistration[] {
  if (!access) return [];
  const hasOwnerReadGrant = (permission: string) => {
    const namespace = permission.split(".")[0];
    // Search queries disclose business records, so a platform-super or global
    // admin flag cannot substitute for the owner API's declared read grant.
    return access.permissions.includes(permission) || (namespace ? access.permissions.includes(`${namespace}.*`) : false);
  };
  return modules.filter((module) => {
    const search = module.recordSearch;
    return Boolean(search && isModuleOperational(access, module.id, false) &&
      search.permissions.some(hasOwnerReadGrant));
  });
}

export function getRecordSearchAuthorizationKey(
  modules: readonly ModuleNavigationRegistration[],
  access: EffectiveAccess | undefined
): string {
  if (!access) return "unauthenticated";
  return JSON.stringify({
    tenantId: access.tenantId,
    membershipId: access.membershipId,
    legalEntityId: access.legalEntityId ?? "",
    permissions: [...access.permissions].sort(),
    entitledModules: [...access.entitledModules].sort(),
    moduleStatuses: Object.entries(access.moduleStatuses).sort(([left], [right]) => left.localeCompare(right)),
    recordSearchModules: getAuthorizedRecordSearchModules(modules, access).map((module) => module.id).sort()
  });
}

export interface BuildCommandPaletteOptions {
  readonly modules: readonly ModuleNavigationRegistration[];
  readonly effectiveAccess?: EffectiveAccess | undefined;
  readonly navigate: NavigateFunction;
  readonly t: TFunction;
  readonly onOpenQuickCreateParty?: () => void;
  readonly onOpenQuickCreateProduct?: () => void;
}

export function buildCommandPaletteItems({
  modules,
  effectiveAccess,
  navigate,
  t,
  onOpenQuickCreateParty,
  onOpenQuickCreateProduct
}: BuildCommandPaletteOptions): CommandItem[] {
  const items: CommandItem[] = [];

  // 1. Navigation items from registered and permitted modules
  for (const mod of modules) {
    if (effectiveAccess && !isModulePermitted(mod, effectiveAccess)) {
      continue;
    }
    const navKey = mod.navigationKey;
    const title = t(`navigation:${navKey}`, mod.id);
    items.push({
      id: `nav-${mod.id}`,
      title,
      category: "navigation",
      keywords: [mod.id, navKey, mod.path],
      onSelect: () => navigate(mod.path)
    });

    // If module has task-level destinations, add permitted sub-destinations to search
    if (mod.destinations && mod.destinations.length > 0) {
      for (const dest of mod.destinations) {
        if (effectiveAccess && isDestinationPermitted(dest, effectiveAccess)) {
          // Avoid duplicate if destination path matches module root
          if (dest.path !== mod.path) {
            items.push({
              id: `nav-${dest.id}`,
              title: dest.fallbackLabel,
              subtitle: title,
              category: "navigation",
              keywords: [dest.id, ...(dest.keywords ?? []), dest.path],
              onSelect: () => navigate(dest.path)
            });
          }
        }
      }
    }
  }

  // Fail-closed helper to check permission in effectiveAccess
  const canPerform = (permission: string, moduleId: string): boolean => {
    if (!effectiveAccess) return false;
    if (!isModuleOperational(effectiveAccess, moduleId, false)) return false;
    if (effectiveAccess.isSuper) return true;
    return hasPermissionInAccess(effectiveAccess, permission);
  };

  // 2. High-frequency Quick Actions guarded by effective permissions (no permissive fallbacks)
  if (canPerform("invoicing.customer_invoice.create", "invoicing")) {
    items.push({
      id: "action-new-customer-invoice",
      title: t("commandPalette.actionNewCustomerInvoice", "إنشاء فاتورة مبيعات جديدة"),
      subtitle: t("commandPalette.subtitleCustomerInvoices", "إدارة وإنشاء فواتير العملاء"),
      category: "actions",
      keywords: ["مبيعات", "فاتورة", "عميل", "بيع", "invoice", "sales", "customer"],
      shortcut: "Alt + I",
      onSelect: () => navigate("/invoicing/customer-invoices/new")
    });
  }

  if (canPerform("invoicing.supplier_invoice.create", "invoicing")) {
    items.push({
      id: "action-new-supplier-invoice",
      title: t("commandPalette.actionNewSupplierInvoice", "إنشاء فاتورة مشتريات جديدة"),
      subtitle: t("commandPalette.subtitleSupplierInvoices", "إدارة وتسجيل فواتير الموردين"),
      category: "actions",
      keywords: ["مشتريات", "فاتورة", "مورد", "شراء", "bill", "purchase", "supplier"],
      shortcut: "Alt + B",
      onSelect: () => navigate("/invoicing/supplier-invoices/new")
    });
  }

  if (canPerform("catalog.product.create", "catalog")) {
    items.push({
      id: "action-new-product",
      title: t("commandPalette.actionNewProduct", "إضافة منتج جديد للكتالوج"),
      subtitle: t("commandPalette.subtitleCatalog", "إدارة المنتجات والخدمات والأسعار"),
      category: "actions",
      keywords: ["منتج", "صنف", "كتالوج", "بضاعة", "product", "item", "catalog"],
      onSelect: () => {
        if (onOpenQuickCreateProduct) {
          onOpenQuickCreateProduct();
        } else {
          navigate("/catalog");
        }
      }
    });
  }

  if (canPerform("directory.party.create", "directory") || canPerform("directory.party.quick_create", "directory")) {
    items.push({
      id: "action-new-party",
      title: t("commandPalette.actionNewParty", "إضافة عميل أو مورد جديد (دليل الجهات)"),
      subtitle: t("commandPalette.subtitleDirectory", "دليل العملاء والموردين والجهات"),
      category: "actions",
      keywords: ["عميل", "مورد", "جهة", "دليل", "customer", "supplier", "party", "directory"],
      onSelect: () => {
        if (onOpenQuickCreateParty) {
          onOpenQuickCreateParty();
        } else {
          navigate("/directory");
        }
      }
    });
  }

  if (canPerform("subledger.read", "subledger")) {
    items.push({
      id: "action-open-subledger",
      title: t("commandPalette.actionOpenSubledger", "تسوية البنود والمطالبات المفتوحة"),
      subtitle: t("commandPalette.subtitleSubledger", "تسوية ومطابقة الحسابات المفتوحة"),
      category: "actions",
      keywords: ["تسوية", "مطالبات", "سداد", "مستحقات", "settlement", "subledger", "open items"],
      onSelect: () => navigate("/subledger")
    });
  }

  if (canPerform("finbase.currency.read", "finbase") || canPerform("ledger.account.read", "accounting")) {
    items.push({
      id: "action-chart-of-accounts",
      title: t("commandPalette.actionChartOfAccounts", "دليل الحسابات وشجرة القيود"),
      subtitle: t("commandPalette.subtitleFinbase", "الدليل المحاسبي وشجرة الحسابات"),
      category: "navigation",
      keywords: ["شجرة", "حسابات", "دليل", "قيود", "chart of accounts", "finbase"],
      onSelect: () => navigate("/finbase")
    });
  }

  if (canPerform("tax.read", "tax")) {
    items.push({
      id: "action-tax-declarations",
      title: t("commandPalette.actionTaxDeclarations", "الإقرارات الضريبية والقيمة المضافة"),
      subtitle: t("commandPalette.subtitleTax", "الإقرارات والضرائب والامتثال"),
      category: "navigation",
      keywords: ["ضريبة", "قيمة مضافة", "إقرار", "tax", "vat"],
      onSelect: () => navigate("/tax")
    });
  }

  if (canPerform("payroll.run.read", "payroll") || canPerform("payroll.run.create", "payroll")) {
    items.push({
      id: "action-payroll-run",
      title: t("commandPalette.actionPayrollRun", "إدارة دورات الرواتب والأجور"),
      subtitle: t("commandPalette.subtitlePayroll", "احتساب الرواتب، السلف وقسائم الموظفين"),
      category: "actions",
      keywords: ["رواتب", "أجور", "سلف", "مرتبات", "payroll", "salary", "payslip"],
      onSelect: () => navigate("/payroll")
    });
  }

  if (canPerform("manufacturing.production.manage", "manufacturing") || canPerform("manufacturing.production.read", "manufacturing")) {
    items.push({
      id: "action-manufacturing-orders",
      title: t("commandPalette.actionManufacturingOrders", "أوامر الإنتاج والتصنيع"),
      subtitle: t("commandPalette.subtitleManufacturing", "إدارة عمليات التشغيل وأوامر الإنتاج"),
      category: "navigation",
      keywords: ["تصنيع", "إنتاج", "أمر تشغيل", "mrp", "production", "manufacturing"],
      onSelect: () => navigate("/manufacturing/orders")
    });
  }

  if (canPerform("quality.read", "quality") || canPerform("quality.inspection.create", "quality")) {
    items.push({
      id: "action-quality-overview",
      title: t("commandPalette.actionQualityOverview", "إدارة الجودة الشاملة والفحوصات"),
      subtitle: t("commandPalette.subtitleQuality", "لوحة أولويات الجودة، الفحوصات والحظر المخزني"),
      category: "navigation",
      keywords: ["جودة", "فحص", "حظر", "مطابقة", "quality", "inspections", "holds", "ncr", "capa"],
      onSelect: () => navigate("/quality")
    });
    items.push({
      id: "action-quality-inspections",
      title: t("commandPalette.actionQualityInspections", "فحوصات الجودة والتشغيل"),
      subtitle: t("commandPalette.subtitleQualityInspections", "أوامر الفحص وورشة تسجيل القياسات"),
      category: "navigation",
      keywords: ["فحص", "عينات", "قياس", "inspection", "samples"],
      onSelect: () => navigate("/quality/inspections")
    });
  }

  if (canPerform("planning.versions.read", "planning") || canPerform("planning.budget.read", "planning")) {
    items.push({
      id: "action-planning-overview",
      title: t("commandPalette.actionPlanningOverview", "الموازنات والتخطيط المالي (FP&A)"),
      subtitle: t("commandPalette.subtitlePlanning", "النظرة المالية الشاملة، الموازنات والانحرافات"),
      category: "navigation",
      keywords: ["موازنة", "تخطيط", "budget", "planning", "fpa", "forecast"],
      onSelect: () => navigate("/planning")
    });
  }
  if (canPerform("planning.versions.edit", "planning")) {
    items.push({
      id: "action-planning-grid",
      title: t("commandPalette.actionPlanningGrid", "طاولة التخطيط المالي"),
      subtitle: t("commandPalette.subtitlePlanningGrid", "إدخال وتعديل الموازنات والتوقعات وحساب المعادلات"),
      category: "navigation",
      keywords: ["جدول", "موازنة", "توزيع", "grid", "spread"],
      onSelect: () => navigate("/planning/grid")
    });
  }

  return items;
}
