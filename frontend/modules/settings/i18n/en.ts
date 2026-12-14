export const en = {
  title: "Company settings",
  subtitle: "Manage module settings from one place while keeping legal-entity scope explicit.",
  scope: {
    title: "Settings scope",
    description: "Settings apply to the legal entity selected in the top bar and do not affect other entities.",
    currentEntity: "Current legal entity",
    selected: "Selected legal entity",
    unavailable: "No legal entity is selected. Choose one from the top bar to view its settings.",
    unknown: "Not selected"
  },
  workspaces: {
    ariaLabel: "Company settings workspaces",
    company: {
      title: "Company data",
      description: "Company identity and core operating data"
    },
    finance: {
      title: "Finance & tax",
      description: "Currency, finance, and tax policies"
    },
    commercial: {
      title: "Sales & purchasing",
      description: "Commercial policies and trading terms"
    },
    operations: {
      title: "Inventory & operations",
      description: "Inventory, counting, and traceability policies"
    }
  },
  tabs: {
    ariaLabel: "Company settings sections",
    scrollPrev: "Previous sections",
    scrollNext: "Next sections",
    companyProfile: "Company data",
    industryProfiles: "Business activities",
    financialFoundation: "Financial foundation",
    tax: "Tax",
    sales: "Sales",
    purchasing: "Purchasing",
    inventoryPolicy: "Inventory policies",
    warehouses: "Warehouses & locations",
    counting: "Counting & adjustments",
    traceability: "Traceability & valuation"
  },
  sectionUnavailable: {
    title: "This section is not available yet",
    description: "Settings for this section will be added here as its capabilities become ready, while keeping the same legal-entity scope."
  },
  industry: {
    title: "Business activities",
    subtitle: "Review activities for this legal entity and check the capabilities and requirements before any change.",
    noAccess: "You do not have permission to view business activity settings.",
    loadError: "Business activity information could not be loaded. Try again.",
    previewError: "The activity preview could not be loaded. Try again.",
    existingSelection: "Selected activities",
    generalBaseline: "General ERP operation is the existing baseline; no profile is selected.",
    preview: "Review requirements",
    previewAllowed: "Requirements are currently available",
    previewBlocked: "This activity is not available for confirmation",
    previewNoChanges: "This review does not change settings, activate modules, or grant permissions.",
    activeCapabilities: "Available capabilities",
    restrictedCapabilities: "Capabilities needing attention",
    missingEntitlements: "Commercial access required",
    none: "None",
    otherCapability: "Other available capability",
    activities: {
      construction: "Construction",
      "real-estate-development": "Real estate development",
      mixed: "Construction and real estate development"
    },
    blockers: {
      "industry.general_is_baseline": "General ERP is already the standard operating mode.",
      "industry.sector_module_unregistered": "The required business capability has not been registered in the platform.",
      "industry.entitlement_unavailable": "A valid commercial access record is unavailable.",
      "industry.entitlement_missing": "Commercial access is missing for one or more required capabilities.",
      "industry.module_not_active": "One or more required capabilities are not operationally active.",
      unknown: "A required prerequisite is not available."
    },
    lifecycle: {
      Requested: "Requested",
      Validating: "Being checked",
      Provisioning: "Being prepared",
      AwaitingGoLive: "Awaiting go-live",
      WindDown: "Being closed safely",
      ReadOnly: "Read-only",
      Disabled: "Disabled",
      Failed: "Setup failed",
      unknown: "Not available"
    },
    capabilities: {
      "platform-kernel": "Platform settings",
      accounting: "Accounting",
      analysis: "Business analysis",
      banking: "Banking",
      catalog: "Product catalog",
      crm: "Customer relations",
      directory: "Contacts directory",
      expenses: "Expenses",
      finbase: "Financial setup",
      "fixed-assets": "Fixed assets",
      hr: "Human resources",
      inventory: "Inventory",
      invoicing: "Invoicing",
      ledger: "General ledger",
      manufacturing: "Manufacturing",
      payments: "Payments",
      payroll: "Payroll",
      planning: "Planning",
      pos: "Point of sale",
      pricing: "Pricing",
      projects: "Projects",
      purchasing: "Purchasing",
      quality: "Quality",
      sales: "Sales",
      construction: "Construction",
      "real-estate-development": "Real estate development",
      service: "Service management",
      subledger: "Subledger",
      support: "Customer support",
      tax: "Tax"
    },
    general: { name: "General ERP", description: "The existing standard ERP operating mode." },
    construction: { name: "Construction", description: "Construction activity profile. Operational capabilities remain unavailable until their owner modules are registered." },
    realEstate: { name: "Real estate development", description: "Development activity profile. Operational capabilities remain unavailable until their owner modules are registered." },
    mixed: { name: "Mixed activities", description: "A combined activity preview for the same legal entity." }
  },
  inventory: {
    title: "Inventory policies",
    subtitle: "Set the adjustment approval method and operational controls for the current legal entity.",
    loading: "Loading inventory settings...",
    unavailable: "You do not have permission to view inventory settings.",
    loadError: "Inventory settings could not be loaded. Try again.",
    saveError: "Inventory settings could not be saved. Review the values and try again.",
    saved: "Inventory settings were saved successfully.",
    retry: "Try again",
    edit: "Edit inventory settings",
    editTitle: "Edit inventory settings",
    editDescription: "Update the inventory adjustment policy, then save your changes.",
    cancel: "Cancel",
    approvalMode: "Inventory adjustment approval",
    approvalModeDescription: "Choose whether an adjustment is posted directly or goes through an approval workflow.",
    directConfirm: "Direct posting",
    directConfirmDescription: "The adjustment is confirmed according to the user's permissions.",
    approvalRequired: "Approval required",
    approvalRequiredDescription: "The adjustment waits for approval before its inventory effect is posted.",
    separationOfDuties: "Enable separation of duties",
    separationOfDutiesDescription: "Prevents the adjustment initiator from approving or posting it when approval is enabled.",
    cutoffDate: "Operational cutoff date",
    cutoffDateDescription: "Optional: prevents inventory operations before this date after it is saved.",
    noCutoffDate: "No cutoff date",
    enabled: "Enabled",
    disabled: "Disabled",
    save: "Save inventory settings",
    savedVersion: "Last saved version: {{version}}",
    readOnly: "You can view these settings only. Inventory policy management permission is required to edit them.",
    currentScope: "Applies to: {{entity}}"
  }
} as const;
