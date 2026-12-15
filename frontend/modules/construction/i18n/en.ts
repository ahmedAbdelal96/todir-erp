export const en = {
  title: "Construction",
  description: "Manage sites, contracts, work and certificates",
  tasks: {
    portfolio: "Construction portfolio", sites: "Projects and sites", estimates: "Estimates", contracts: "Contracts and variations",
    "work-packages": "Work packages", activities: "Daily execution", certificates: "Claims and certificates",
    funding: "Site funding and advances", "opening-batches": "Opening balances", statements: "Statements and follow-up"
  },
  singular: {
    sites: "Site", estimates: "Estimate", contracts: "Contract", "work-packages": "Work package",
    activities: "Site activity", certificates: "Certificate", funding: "Funding record", "opening-batches": "Opening batch"
  },
  fields: {
    name: "Name", number: "Number", state: "Status", project: "Project", site: "Site", contract: "Contract",
    siteCode: "Site code", currency: "Currency", direction: "Contract direction", party: "Counterparty",
    contractValue: "Contract value", certifiedGross: "Certified gross", certifiedNet: "Certified net",
    financialSummary: "Contract and certified work", financialNoRecords: "No contracts or certificates recorded",
    reference: "Reference", signedOn: "Signed date", effectiveOn: "Effective date", sourceEstimate: "Source estimate",
    section: "Section", description: "Description", basis: "Pricing basis", unit: "Unit", quantity: "Quantity",
    materialRate: "Material rate", laborRate: "Labor rate", equipmentRate: "Equipment rate", subcontractRate: "Subcontract rate",
    overheadRate: "Overhead rate", sellingRate: "Selling rate", fixedAmount: "Fixed amount", marginPercent: "Margin %", markupPercent: "Markup %",
    rate: "Rate", feePercent: "Fee %", responsibility: "Material responsibility", contractLine: "Contract line",
    assignment: "Executor", subcontract: "Subcontract", subcontractLine: "Subcontract line", workPackage: "Work package", kind: "Type",
    occurredOn: "Date", sourceReference: "Source reference", notes: "Notes", evidence: "Evidence reference",
    periodStart: "Period start", periodEnd: "Period end", externalReference: "External certificate reference",
    mode: "Entry basis", requestedQuantity: "Requested quantity", acceptedQuantity: "Accepted quantity",
    requestedAmount: "Requested amount", acceptedAmount: "Accepted amount", previousQuantity: "Previously certified",
    currentQuantity: "Current quantity", grossAmount: "Gross amount", adjustmentTotal: "Adjustments", netAmount: "Net amount",
    amount: "Amount", payment: "Payment", reason: "Reason", sourceName: "Source file or workbook",
    rowKey: "Source row reference", lines: "Lines", adjustments: "Commercial adjustments", rows: "Opening rows",
    estimatedCost: "Estimated cost", sellingAmount: "Selling amount", ownerInvoice: "Linked invoice", coverage: "Source coverage",
    readAt: "Last refreshed", category: "Category", sourceCount: "Source records", sourceUpdatedAt: "Source updated",
    supplierInvoiceNumber: "Actual supplier invoice number", supplierInvoiceDate: "Supplier invoice date",
    paymentId: "Completed payment", purchaseOrderId: "Purchase order", purchaseOrderLineId: "Purchase order line",
    currencyCode: "Currency", evidenceReference: "Evidence reference", sourceEstimateId: "Source estimate",
    allocations: "Project allocations", handoffAmount: "Amount to invoice", importFile: "CSV or tab-separated file", unitCode: "Unit code",
    handoverDate: "Handover date", handedOverScope: "Handed-over scope", recipient: "Recipient", unresolvedItems: "Unresolved items",
    outstandingObligations: "Outstanding contractual obligations", handoverDocuments: "Handover documents", handoverDocument: "Handover document", correctionReason: "Correction reason",
    sites: "Sites", activePackages: "Active work packages", recordedActivities: "Recorded activities", certifiedDocuments: "Certified documents", projectName: "New project name", awardedOn: "Award date", quoteDate: "Quotation date", validUntil: "Valid until", ownerBatch: "Finalized Subledger batch", siteExpenses: "Expenses recorded for this site", merchant: "Merchant or provider"
  },
  choices: {
    Customer: "Customer", Subcontract: "Subcontractor", UnitRate: "Unit rate", Fixed: "Fixed price",
    Milestone: "Milestone", TimeRate: "Time rate", EligibleCostPlus: "Eligible cost plus fee", FeeOnly: "Fee only",
    Company: "Company", Counterparty: "Counterparty", Shared: "Shared", NotApplicable: "Not applicable",
    Self: "Self-performed", Measurement: "Work measurement", Labor: "Labor activity", Equipment: "Equipment usage",
    Material: "Material observation", Note: "Site note", Current: "Current period", Cumulative: "Cumulative",
    Retention: "Retention", RetentionRelease: "Retention release", AdvanceRecovery: "Advance recovery", Deduction: "Deduction", Addition: "Addition",
    Receipt: "Receipt attribution", Advance: "Employee advance reference", ManagedSpend: "Managed spend", Observation: "External payment observation",
    ContractLine: "Contract line", CertifiedQuantity: "Previously certified quantity", CertifiedValue: "Previously certified value",
    Receivable: "Receivable", Payable: "Payable"
  },
  states: {
    Draft: "Draft", Issued: "Issued", Awarded: "Awarded", Active: "Active", Recorded: "Recorded",
    Certified: "Certified", Disputed: "Disputed", Corrected: "Corrected", Completed: "Completed", Closed: "Closed",
    Cancelled: "Cancelled", Terminated: "Terminated", Validated: "Validated", Applied: "Applied", Pending: "Pending", Linked: "Linked", NeedsResolution: "Needs resolution"
  },
  coverage: { Complete: "Complete", Partial: "Partial", Unavailable: "Unavailable" },
  statementKinds: {
    ActivityCount: "Site activity count", ContractValue: "Contract value", ClaimedGross: "Claimed gross", RemainingQuantity: "Remaining quantity", CertifiedGross: "Certified gross",
    CertifiedNet: "Certified net", Retention: "Retention", RetentionRelease: "Retention release", AdvanceRecovery: "Advance recovery",
    Deduction: "Deduction", Addition: "Addition", ManagedSpend: "Managed spend", AllocatedFunding: "Allocated funding",
    ActualCost: "Actual cost", OpenCommitment: "Open commitments", Forecast: "Forecast", OpenReceivable: "Open receivables",
    OpenPayable: "Open payables", Invoice: "Invoices", Settlement: "Settlements", Other: "Other source"
  },
  statementCategories: {
    Measurement: "Work measurement", Labor: "Labor activity", Equipment: "Equipment usage", Material: "Material observation",
    Note: "Site note", Customer: "Customer", Subcontract: "Subcontractor", Receipt: "Receipt",
    Advance: "Employee advance", ManagedSpend: "Managed spend", Observation: "External payment observation", Other: "Other"
  },
  issues: {
    FinancialFiguresRestricted: "Financial figures are restricted for your role.",
    ProjectCostsRestricted: "Project costs are restricted for your role.",
    ForecastUnavailable: "The project forecast is unavailable.",
    BillingRestricted: "Billing information is restricted for your role.",
    SettlementRestricted: "Settlement information is restricted for your role.",
    InvoiceLinkLimit: "Some invoice links could not be included. Open the source records to review them.",
    ReceivableSourceIncomplete: "Some receivable source records are incomplete.",
    PolicyEffectsNotIncluded: "The statement excludes financial policy effects that have not been approved.",
    InvoiceCorrectionsNotIncluded: "Invoice corrections are not included. Review the source invoices.",
    ExpenseSourceIncomplete: "Some linked site expenses could not be reconciled with their current owner records.",
    Other: "Some source information could not be included."
  },
  sources: { construction: "Construction", projects: "Projects", subledger: "Subledger", Other: "Other source" },
  actions: {
    create: "Add", save: "Save", cancel: "Cancel", back: "Back to list", refresh: "Refresh", retry: "Retry",
    details: "View details", edit: "Edit draft", revise: "Revise", correct: "Record correction", issue: "Issue",
    award: "Record award", agree: "Record agreement", record: "Record", certify: "Certify", dispute: "Record dispute",
    complete: "Complete", correctHandover: "Correct handover details", terminate: "Terminate contract", close: "Close", cancelRecord: "Cancel record", validate: "Validate", apply: "Apply",
    handoff: "Send to invoicing", addLine: "Add line", remove: "Remove", paste: "Paste BOQ", import: "Import rows",
    addAdjustment: "Add adjustment", addRow: "Add row", search: "Search", clear: "Clear filters", select: "Select",
    print: "Print certificate", load: "Show statement", allocate: "Allocate to projects", pasteOpening: "Paste opening rows",
    selectProject: "Select existing project", createProject: "Create project", linkProject: "Link project",
    openPayments: "Open Payments", openExpenses: "Open Expenses", recordSiteExpense: "Record site expense", reconcileOwner: "Reconcile with Subledger", quote: "Create quotation",
    releaseOnly: "Release retention only", includeWorkLines: "Include work lines"
  },
  messages: {
    empty: "No records yet.", emptyHint: "Add the first record to begin.", noResults: "No matching records.",
    loadError: "Unable to load the data. Please try again.", saveError: "The operation could not be confirmed. Retry to check the result.",
    conflict: "This record was changed by another user. Refresh the record before continuing.",
    forbidden: "You do not have permission for this action.", required: "Complete the required fields.",
    invalidDecimal: "Enter a valid nonnegative decimal.", invalidPaste: "Check the highlighted rows. Each row needs a description and a valid quantity.",
    noSelection: "Select a project to view its statement.", unavailable: "Source data is unavailable or incomplete.",
    oneItemPerLine: "Enter one item per line.", handoverEvidenceOptional: "Attach verified supporting files when available. A file is recorded only after platform security checks.",
    noneRecorded: "None recorded", noHandoverDocuments: "No documents attached", handoverEvidenceUnverified: "A selected document is not verified and ready.", handoverUploadFailed: "The document could not be uploaded.", handoverUploadUnavailable: "Document storage is unavailable. Try again later.",
    commercialOnly: "Commercial calculation only. Financial posting requires the applicable approved policy.",
    correction: "The original remains in the record. Provide a reason for the correction.",
    pasteHint: "Paste tab-separated rows in this order. Section, description, quantity, material rate, labor rate, equipment rate, subcontract rate, overhead rate, selling rate.",
    handoff: "This creates or links a source-aware invoice draft. It does not post a financial transaction.",
    external: "Record the actual external reference. Do not enter an invented number.", noSiteExpenses: "No expenses are linked to this site yet.",
    openingPasteHint: "Paste tab-separated rows in this order. Source row reference, type, quantity, amount, currency, reference. Use Contract line, Previously certified quantity, Previously certified value or Managed spend for the type. Map contract lines after import.",
    loading: "Loading", noValue: "Unavailable", source: "Source", updated: "Updated",
    statementEmpty: "No source values are available for this project.", confirm: "Confirm this action.",
    importFileError: "Choose a CSV, TSV or text file smaller than 1 MB.",
    importHint: "Paste rows with a header, or select a CSV or tab-separated file. Map each field to its source column before validation.",
    importRowError: "Check this row and its mapped values.", importRowValid: "Valid", noColumn: "No column",
    stale: "This statement may be out of date. Refresh to check the latest sources.",
    reconcileOwner: "Match every receivable and payable to its finalized Subledger row. The source reference, currency, amount and party must agree. Links are permanent."
  }
} as const;
