export const en = {
  title: "Imports & opening balances",
  hub: {
    title: "Owner Imports & Opening Hub",
    subtitle: "Open the authorized owner workspaces to enter master data and opening balances for each business domain.",
    noticeTitle: "Direct owner-backed workflows",
    noticeBody: "Only available owner workspaces are shown, based on your permissions and active modules. Complete data entry and posting within those workspaces.",
    openWorkspace: "Open workspace",
    emptyTitle: "No available workspaces",
    emptyDescription: "You do not currently have permission to access any onboarding or opening-balance workspaces.",
    areas: {
      directory: { title: "Directory & Parties", description: "Manage and import customers, suppliers, and contacts." },
      catalog: { title: "Catalog & Items", description: "Import products, services, units, and categories." },
      warehouses: { title: "Warehouses & Locations", description: "Configure storage locations before entering opening stock." },
      finance: { title: "Currencies & Finance Base", description: "Review supported currencies and financial foundation settings." },
      inventory: { title: "Inventory & Opening Stock", description: "Record opening inventory balances using the inventory opening workflow." },
      accounting: { title: "Accounting & Opening Balances", description: "Review ledger readiness and configure available accounting and opening workflows for the company’s ledger mode." },
      banking: { title: "Banking & Treasury", description: "Review and configure bank accounts and cashboxes." },
      organization: { title: "Organization & Numbering", description: "Configure legal entities, branches, and document numbering." }
    }
  },
  wizard: {
    title: "Party data import wizard", uploadTitle: "Upload file", uploadDescription: "Choose a data file (CSV / Excel)",
    mappingTitle: "Map fields", mappingDescription: "Connect file columns to system fields", validationTitle: "Validate and test",
    validationStepDescription: "Check data quality and run a preview", executionTitle: "Run import", executionDescription: "Import records into the database",
    displayName: "Business / company name", legalName: "Legal name", taxId: "Tax ID (VAT)", partyType: "Party type (organization / individual)", email: "Email address", phone: "Phone number",
    selectFile: "Choose the data file to import", supportedFormats: "Supported formats: CSV and Excel (.xlsx). Maximum file size: 25 MB.", selectedFile: "Selected file", records: "records",
    mapColumnsTitle: "Map file columns to system fields", mapColumnsDescription: "Match each imported column to the corresponding field in the Directory.",
    sourceColumn: "File column", targetField: "System field", fieldStatus: "Field status", mapColumn: "Map {{column}}", ignoreColumn: "— Ignore this column —",
    requiredField: "Required *", optionalField: "Optional", validationResults: "Validation and test run results",
    validationDescription: "The data structure was checked against validation rules before any records are written to the database.", totalRecords: "Total records",
    validRecords: "Records ready to import", invalidRecords: "Records with errors", sampleErrors: "Detected errors (sample):",
    sampleErrorTax: "Row {{row}}: The tax ID is invalid. It must contain 15 digits and start with 3.", sampleErrorEmail: "Row {{row}}: The email address format is invalid.",
    sampleErrorName: "Row {{row}}: The business name is empty but required.", completeTitle: "Partial import completed",
    completeDescription: "{{created}} records were imported into the Directory. {{errors}} invalid records were excluded, and an error reconciliation report was created.",
    downloadErrors: "Download excluded error report (CSV)", backToDirectory: "Back to Directory"
  }
} as const;
