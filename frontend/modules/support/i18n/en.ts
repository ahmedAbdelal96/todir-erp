export const en = {
  moduleName: "Helpdesk & Customer Support",
  notifications: { caseAssigned: "Support case assignment update", caseAssignedSummary: "Open the case to check its current status and assignment." },
  tabs: {
    overview: "Support Overview",
    inbox: "Agent Inbox & Cases",
    queues: "Queues & Routing",
    sla: "SLA & Escalations",
    knowledge: "Knowledge & Known Issues",
    reports: "Reports & Analytics",
    admin: "Support Admin, Privacy & Import"
  },
  statuses: {
    New: "New",
    Open: "Open",
    Resolved: "Resolved",
    Closed: "Closed",
    Cancelled: "Cancelled",
    Merged: "Merged"
  },
  locales: { ar: "Arabic", en: "English" },
  queues: { default: "New / Unassigned" },
  waitingOn: {
    None: "Not Waiting",
    Customer: "Waiting on Customer",
    InternalTeam: "Waiting on Internal Team",
    ThirdParty: "Waiting on Third Party"
  },
  priorities: {
    Low: "Low",
    Normal: "Normal",
    High: "High",
    Urgent: "Urgent"
  },
  severities: {
    Minor: "Minor",
    Normal: "Normal",
    Major: "Major",
    Critical: "Critical"
  },
  channels: {
    Manual: "Manual",
    Email: "Email",
    WhatsApp: "WhatsApp",
    Phone: "Phone",
    Portal: "Customer Portal",
    Chat: "Live Chat"
  },
  presence: {
    Available: "Available",
    Busy: "Busy",
    Away: "Away",
    Offline: "Offline"
  },
  handoffStates: {
    Requested: "Referral Requested",
    Accepted: "Accepted by Owner",
    InProgress: "In Progress at Owner",
    Completed: "Owner Record Created",
    Rejected: "Rejected",
    Cancelled: "Cancelled"
  },
  handoffCapabilities: {
    service: "Field Service & Maintenance",
    quality: "Quality Management",
    returns: "Sales Returns",
    refunds: "Payments Refund Review",
    crm: "CRM Commercial Referral"
  },
  fulfillmentStates: {
    NotRequired: "Not required",
    Pending: "Pending fulfillment",
    PartiallyFulfilled: "Partially fulfilled",
    Fulfilled: "Fully fulfilled",
    Backordered: "Backordered",
    unknown: "Not specified"
  },
  knowledgeStatuses: {
    Draft: "Draft",
    InReview: "In Review",
    Published: "Published",
    Retired: "Retired"
  },
  knownIssueStatuses: {
    Open: "Open",
    Mitigated: "Mitigated (Workaround Available)",
    Resolved: "Resolved",
    Retired: "Retired"
  },
  actions: {
    newCase: "Create Support Case",
    claim: "Claim Case",
    assign: "Assign Agent",
    assignNext: "Assign Next from Queue",
    replyCustomer: "Send Customer Reply",
    addInternalNote: "Add Internal Note",
    saveTriage: "Save Triage",
    resolveCase: "Mark Resolved",
    closeCase: "Close Case",
    reopenCase: "Reopen Case",
    cancelCase: "Cancel Case",
    setWaiting: "Update Waiting On",
    mergeCase: "Merge Into Case",
    splitCase: "Split Case",
    logPhone: "Log Phone Call",
    addReference: "Link Business Reference",
    createHandoff: "Create Business Handoff",
    executeHandoff: "Execute at Owner",
    escalate: "Escalate Case",
    ensureSla: "Apply SLA Policy",
    overrideSla: "Audited SLA Override",
    monitorSla: "Run SLA Monitor",
    previewRouting: "Preview Routing",
    commitRouting: "Commit Routing",
    useTemplate: "Insert Reply Template",
    insertKnowledge: "Insert Knowledge Answer",
    aiSummarize: "Summarize Case",
    aiClassify: "Suggest Classification",
    aiDraftReply: "Draft Reply",
    aiTranslate: "Suggest Translation",
    aiDuplicates: "Check Duplicates",
    aiKnownIssues: "Match Known Issues",
    aiHandoffSummary: "Handoff Summary",
    backToInbox: "Back to Inbox",
    retry: "Retry",
    cancel: "Cancel",
    save: "Save",
    createArticle: "Create Knowledge Article",
    openArticle: "Open Article",
    portalReply: "Send Reply to Support",
    submit: "Confirm",
    refresh: "Refresh",
    openCase: "Open Case",
    exportPrivacy: "Export Privacy Package",
    toggleLegalHold: "Manage Legal Hold",
    redactCase: "Redact Sensitive Data",
    redactConfirmTitle: "Confirm sensitive-data redaction",
    redactConfirmDescription: "This will redact sensitive data in the selected case and record the action in the audit trail. Redaction cannot be undone.",
    grantPortalScope: "Grant Portal Scope",
    resolveIdentity: "Resolve External Identity",
    linkIdentity: "Link Identity to Customer"
  },
  perspectives: {
    all: "All Cases",
    mine: "My Cases",
    unassigned: "Unassigned",
    open: "Open",
    resolved: "Resolved",
    closed: "Closed",
    critical: "Critical & Urgent",
    waitingCustomer: "Waiting Customer",
    waitingInternal: "Waiting Internal"
  },
  labels: {
    ready: "Loaded",
    caseNumber: "Case Number",
    subject: "Subject",
    description: "Description",
    customer: "Customer Account",
    requesterContact: "Requester / Contact",
    channel: "Channel",
    status: "Status",
    priority: "Priority (Work Order)",
    severity: "Severity (Impact)",
    waitingOn: "Waiting On",
    assignedAgent: "Assigned Agent",
    queue: "Queue",
    category: "Category",
    createdAt: "Created At",
    updatedAt: "Updated At",
    timeline: "Conversation & History",
    caseContext: "Case context and next action",
    customerVisibleBadge: "Customer Visible",
    internalOnlyBadge: "Internal Note (Team Only)",
    replyPlaceholder: "Write your customer-facing reply...",
    internalNotePlaceholder: "Write an internal note for your team (never visible to customer)...",
    resolutionCode: "Resolution Code",
    resolutionNotes: "Internal Resolution Notes",
    publicResolution: "Customer-Facing Resolution Summary",
    reason: "Reason",
    slaFirstResponse: "First Response Due",
    slaResolution: "Resolution Due",
    slaBreached: "Breached",
    slaOnTrack: "On Track",
    slaPausedSeconds: "Paused Seconds",
    noData: "No matching records found",
    noPermission: "You do not have permission to view this section.",
    loading: "Loading data...",
    errorGeneric: "Unable to load data. Please try again.",
    unknownCustomer: "Unknown requester (not linked to customer)",
    aiDisclaimer: "AI Suggestion — Requires agent review and approval before sending or executing.",
    handoffDisclaimer: "Handoff completion means only that the owner record was created, not that a refund was paid, a return was received, or a field visit finished.",
    legalHoldActive: "Legal Hold Active — Redaction and deletion blocked",
    phoneDirection: "Call Direction",
    phoneNumber: "Phone Number",
    phoneDuration: "Duration (Seconds)",
    phoneOutcome: "Call Outcome",
    sourceModule: "Source Module",
    sourceType: "Document Type",
    sourceId: "Source ID",
    referenceLabel: "Reference Label",
    targetCapability: "Target Capability",
    requestType: "Request Type",
    salesOrderId: "Sales Order ID",
    salesLineId: "Sales Order Line ID",
    returnQuantity: "Return Quantity",
    refundAmount: "Requested Refund Amount",
    currencyCode: "Currency",
    paymentId: "Original Payment ID",
    portalTitle: "Customer Support Portal",
    portalSubtitle: "Ask for help, track your authorized cases, and search public knowledge",
    csatScore: "Service Rating (1 to 5)",
    csatComment: "Feedback on resolution",
    csatSubmit: "Submit Rating",
    knowledgeSearchPlaceholder: "Search support articles and guidance...",
    slug: "Slug",
    title: "Title",
    locale: "Locale",
    body: "Body",
    code: "Code",
    workaround: "Approved Workaround",
    targetCaseId: "Target Case ID",
    escalationType: "Escalation Type",
    trigger: "Escalation Trigger",
    dateFrom: "From Date",
    dateTo: "To Date",
    batchReference: "Batch Reference",
    sourceSystem: "Source System",
    legacyPayload: "Legacy source file",
    uploadImportFile: "Upload import file",
    advancedImport: "Advanced import options",
    validateImport: "Review errors and duplicates",
    commitImport: "Confirm import",
    reconcileImport: "View final reconciliation",
    legalHoldRelease: "Release legal hold",
    legalHoldActiveOption: "Legal hold active",
    importStepSource: "1. Source data",
    importStepReview: "2. Review validation",
    importStepConfirm: "3. Confirm import",
    rowReference: "Row reference",
    externalCaseId: "Legacy case ID",
    validationIssues: "Validation notes",
    noValidationIssues: "Ready to import",
    importValidationIssue: "This data needs correction",
    importIssues: {
      unknownRequester: "Requester is unknown; the case will be imported without a customer link",
      historicalSlaUnknown: "Historical SLA evidence is unavailable from the legacy source",
      agentUnmapped: "The legacy agent is not mapped to a system agent",
      rowReferenceInvalid: "Row reference is duplicated or invalid",
      externalCaseIdInvalid: "Legacy case ID is duplicated or invalid",
      subjectInvalid: "Case subject is invalid",
      stateInvalid: "Case state is not supported",
      priorityInvalid: "Priority is not supported",
      severityInvalid: "Impact severity is not supported",
      channelInvalid: "Communication channel is not supported",
      createdAtInvalid: "Creation date is invalid",
      waitingOnRequiresOpen: "Waiting reason requires an open case",
      messageCountInvalid: "Message count is invalid",
      messageReferenceInvalid: "Message reference is duplicated or invalid",
      messageTextInvalid: "Message text is invalid",
      messageVisibilityInvalid: "Message visibility is not supported",
      messageCreatedAtInvalid: "Message creation date is invalid"
    },
    customerMessage: "Message from you",
    supportMessage: "Reply from Support",
    metricUnavailable: "No eligible measurements in this period"
  },
  overview: {
    kpiOpenBacklog: "Open Backlog",
    kpiAtRisk: "SLA At-Risk / Breached",
    kpiCsat: "Average CSAT",
    quickActions: "Quick Actions",
    overloadedQueues: "Active Support Queues",
    atRiskCases: "Cases Requiring SLA Attention",
    recurringIssues: "Recurring Known Issues",
    openCasesCount: "open cases"
  },
  reports: {
    scope: "Report period and scope",
    freshness: "Latest refresh from authoritative data",
    metricDefinition: "Measurement definition",
    units: { hours: "hours", minutes: "minutes", seconds: "seconds" },
    metrics: {
      casesCreated: "Cases created",
      casesResolved: "Cases resolved",
      openBacklog: "Open case backlog",
      firstResponseAverageSeconds: "Average first-response time",
      resolutionAverageSeconds: "Average resolution time",
      firstResponseSlaMetPercent: "First-response SLA met",
      resolutionSlaMetPercent: "Resolution SLA met",
      firstResponseBreaches: "First-response breaches",
      resolutionBreaches: "Resolution breaches",
      reopenRatePercent: "Reopen rate",
      csatAverage: "Average customer satisfaction"
    },
    definitions: {
      casesCreated: "Cases created in the selected UTC period.", casesResolved: "Cases resolved or closed in the selected UTC period.", openBacklog: "New and open cases in the selected creation scope.", firstResponseAverageSeconds: "Average time to the first customer-visible agent response; cases without a response are excluded.", resolutionAverageSeconds: "Average time to resolution or closure; unresolved cases are excluded.", firstResponseSlaMetPercent: "Eligible cases with a recorded first-response deadline that met it.", resolutionSlaMetPercent: "Eligible cases with a recorded resolution deadline that met it.", firstResponseBreaches: "Cases with a breached first-response SLA.", resolutionBreaches: "Cases with a breached resolution SLA.", historicalSlaUnknown: "Cases without persisted SLA evidence; no outcome is inferred.", csatAverage: "Average submitted customer rating.", reopenRatePercent: "Reopened cases divided by cases created in scope.", escalationRatePercent: "Cases with an escalation created in scope divided by cases created in scope.", firstContactResolutionPercent: "Resolved cases without a handoff or reopen within seven days, divided by resolved cases."
    }
  },
  messages: {
    caseCreated: "Support case created successfully.",
    replySent: "Customer reply sent successfully.",
    noteAdded: "Internal note saved.",
    statusUpdated: "Case status updated successfully.",
    triageSaved: "Triage classification, priority, and severity saved.",
    claimed: "Case claimed and assigned to you.",
    assigned: "Case assigned successfully.",
    handoffCreated: "Business handoff created successfully.",
    handoffExecuted: "Business handoff executed at owner module.",
    slaEnsured: "SLA policy applied to case.",
    slaOverridden: "Audited SLA override recorded.",
    csatSubmitted: "Thank you! Your rating has been recorded.",
    identityLinked: "External identity linked to customer record.",
    legalHoldUpdated: "Legal hold status updated.",
    redacted: "Sensitive case data redacted."
  },
  errors: {
    "support.idempotency_required": "An idempotency key is required for this operation.",
    "support.invalid_case_transition": "This case status transition is not allowed.",
    "support.waiting_on_required": "Please specify the waiting reason.",
    "support.case_not_found": "Support case not found.",
    "support.case_claim_conflict": "This case was already claimed by another agent.",
    "support.portal_scope_denied": "You do not have portal access to this case.",
    "support.privacy_legal_hold_active": "Legal hold is active and blocks redaction.",
    "support.queue_empty": "No unassigned cases are currently in this queue.",
    "support.sla_policy_not_found": "No matching SLA policy was found for this case.",
    "support.handoff_context_scope_invalid": "Handoff legal entity or customer does not match the case.",
    "support.import_file_empty": "The import file is empty.",
    "support.import_payload_invalid": "The import file structure is invalid. Check the JSON, NDJSON, or CSV fields.",
    "support.import_created_at_invalid": "Each row must contain a valid creation date; optional dates must be blank or valid dates.",
    "support.import_message_count_invalid": "Each row must contain a messages array.",
    "support.import_message_created_at_invalid": "Each message must contain a valid creation date."
  },
  customer360: {
    title: "Customer 360 Context",
    unknownCustomerHint: "This case is not yet linked to a customer record. Link the requester identity to load full history.",
    permissionHidden: "You do not have permission to view this section.",
    equipment: "Installed Equipment",
    tabs: {
      cases: "Previous Cases",
      orders: "Sales Orders",
      invoices: "Invoices",
      payments: "Payments",
      service: "Service & Equipment",
      quality: "Quality"
    }
  },
  handoff: {
    titles: {
      service: "Field Service Request",
      quality: "Quality Complaint Review",
      returns: "Sales Return Request",
      refunds: "Payments Refund Review Request",
      crm: "Commercial Opportunity Referral"
    },
    submitActions: {
      service: "Submit Service Request",
      quality: "Submit Quality Complaint for Review",
      returns: "Submit Return Request to Sales",
      refunds: "Submit Refund Review Request",
      crm: "Submit Commercial Referral"
    },
    selectOrder: "Select delivered Sales Order",
    deliveredQty: "Delivered",
    requestedQty: "Return Qty",
    returnReason: "Please enter a return reason.",
    lineRequired: "Select at least one eligible order line.",
    invalidQty: "Requested quantity or amount is invalid or exceeds available limit.",
    selectPayment: "Select original customer payment",
    refundReviewNotice: "This submits a Refund Review request to Payments; no payout is executed here.",
    crmContactReuse: "Existing customer contact details are reused automatically without duplicating customer records.",
    qualityNotNcrNotice: "A customer complaint opens a Quality Issue for review and does not automatically create an NCR.",
    createAndExecute: "Submit & Execute Handoff",
    alreadyReturnedQty: "Prior Return Req",
    remainingReturnableQty: "Remaining Returnable",
    refundableAmount: "Remaining Refundable",
    alreadyRefundedQty: "Prior Refund Req",
    paymentNotEligible: "This payment is not completed or has no remaining refundable balance.",
    referralDelivery: "Referral Delivery",
    ownerProgress: "Owner Progress",
    resumePending: "Resume Pending Handoff",
    pendingLockedNotice: "An unfinished handoff with the same logical operation exists. Resume the original execution or discard this draft to start a new request.",
    discardAndNew: "Discard Draft & Start New",
    ownerStatuses: {
      New: "New",
      Triaged: "Triaged",
      InProgress: "In Progress",
      Open: "Open",
      NcrOpened: "NCR Opened",
      Requested: "Requested",
      UnderReview: "Under Review",
      Approved: "Approved",
      Rejected: "Rejected",
      Cancelled: "Cancelled",
      Converted: "Converted",
      Received: "Received",
      Resolved: "Resolved",
      Closed: "Closed",
      Working: "Working",
      Qualified: "Qualified",
      Disqualified: "Disqualified"
    },
    ownerTypes: {
      SalesReturn: "Sales Return Request",
      RefundReview: "Payments Refund Review",
      ServiceRequest: "Field Service Request",
      QualityIssue: "Quality Issue",
      Lead: "CRM Lead"
    }
  },
  phoneDirections: {
    Inbound: "Inbound Call",
    Outbound: "Outbound Call"
  },
  portal: {
    unauthenticated: "Please sign in with your Customer Portal account to view or submit support requests.",
    signIn: "Sign in to Portal",
    accountScope: "Customer Account",
    siteScope: "Site",
    noScope: "Your account does not currently have an active portal access scope.",
    attachments: "Attachments",
    uploadAttachment: "Upload attachment",
    noFileSelected: "No file selected",
    downloadAttachment: "Download",
    attachmentUploaded: "Attachment uploaded and linked to the case."
  },
  extraLabels: {
    selectOrder: "Sales Order",
    selectInvoice: "Customer Invoice",
    selectProduct: "Product",
    selectServiceRequest: "Service Request",
    searchRecord: "Select Record",
    selectRecordRequired: "Please select a business record before saving.",
    selectTargetCase: "Select Target Case to Merge Into",
    insertDraft: "Insert into Reply Draft",
    appendDraft: "Append to Draft",
    knowledgeQuickInsert: "Insert from Knowledge Base",
    escalationType: "Escalation Type",
    createEscalation: "Escalate Case",
    grantScopeTitle: "Grant Portal Access Scope",
    portalRole: "Portal Role",
    externalIdentity: "Portal Identity",
    loadSampleImport: "Load Sample Import",
    createTemplate: "Create Reply Template",
    templateCode: "Template Code",
    templateName: "Template Name",
    templateBody: "Template Body"
  },
  help: {
    overview: {
      summary: "Customer Support command center for tracking open backlog, SLA commitments, and recurring issues.",
      workflowSteps: [
        "Review open backlog and SLA at-risk indicators.",
        "Select any case or queue to jump directly into resolution.",
        "Use Create Support Case for immediate phone or manual intake."
      ],
      keyConcepts: [
        { term: "Support Case", definition: "One coherent record for a customer problem across all channels and handoffs." },
        { term: "Waiting On", definition: "An operational pause reason on an Open case, separate from lifecycle status." }
      ],
      proTips: ["Use the Agent Inbox for continuous daily work without losing context."],
      faqs: [{ question: "Do we need routing rules before handling cases?", answer: "No, small teams can create, assign, reply, and resolve immediately with safe defaults." }]
    },
    inbox: {
      summary: "Daily agent workspace for filtering cases by perspective, claiming work, and resolving issues.",
      workflowSteps: [
        "Choose a work perspective (My Cases, Unassigned, Critical, Open).",
        "Claim a case or open it to view the full omnichannel timeline.",
        "Create a new case directly during a customer call."
      ],
      keyConcepts: [
        { term: "Priority vs Severity", definition: "Priority drives work order; Severity measures business impact." }
      ],
      proTips: ["Click any row to open the full Case Resolution Workspace."],
      faqs: [{ question: "What is the difference between Reply and Internal Note?", answer: "Customer Replies are sent to the customer channel; Internal Notes stay strictly internal." }]
    },
    queues: {
      summary: "Manage support queues, agent operational presence, and deterministic routing.",
      workflowSteps: [
        "Set your presence (Available, Busy, Away) for routing capacity.",
        "Select a queue to inspect waiting cases.",
        "Use Assign Next to atomically claim the highest-priority case."
      ],
      keyConcepts: [
        { term: "Operational Presence", definition: "Controls support routing capacity only and is never HR attendance." }
      ],
      proTips: ["Preview routing before committing to verify rule explainability."],
      faqs: [{ question: "What happens if two agents click Assign Next simultaneously?", answer: "Database row locking ensures each case is assigned to only one agent." }]
    },
    sla: {
      summary: "Monitor SLA commitments, breaches, audited overrides, and escalations.",
      workflowSteps: [
        "Inspect cases approaching or past first-response and resolution targets.",
        "Run SLA Monitor to persist breach evidence.",
        "Record an audited SLA override with a mandatory reason when justified."
      ],
      keyConcepts: [
        { term: "Historical Truth", definition: "Policy changes or overrides never rewrite historical breach evidence." }
      ],
      proTips: ["Only Waiting on Customer pauses the SLA clock when configured by policy."],
      faqs: [{ question: "Does internal waiting stop the customer clock?", answer: "No, SLA measures the commitment to the customer." }]
    },
    knowledge: {
      summary: "Manage Arabic/English Knowledge articles, reply templates, and known issues.",
      workflowSteps: [
        "Search published Knowledge articles for quick insertion into replies.",
        "Create draft versions, submit for review, and publish.",
        "Track known issues with approved workarounds."
      ],
      keyConcepts: [
        { term: "Customer Visibility", definition: "Only published public/portal articles appear in the Customer Portal." }
      ],
      proTips: ["Use reply templates with safe placeholders for consistent responses."],
      faqs: [{ question: "Are raw tickets published automatically?", answer: "No, Knowledge requires explicit review and publication." }]
    },
    reports: {
      summary: "Authoritative Support KPIs with documented definitions and drill-through to underlying cases.",
      workflowSteps: [
        "Select date range and optional queue or status filters.",
        "Review metric definitions and values.",
        "Click any metric to drill through to the underlying cases."
      ],
      keyConcepts: [
        { term: "Imported History", definition: "Legacy cases without historical SLA evidence remain explicitly Unknown." }
      ],
      proTips: ["Every metric links directly to actionable underlying cases without routine Excel exports."],
      faqs: [{ question: "Is agent online time used as employee performance?", answer: "No, reports measure resolution outcomes, SLA, and CSAT only." }]
    },
    admin: {
      summary: "Manage external identities, portal access scopes, privacy controls, and legacy imports.",
      workflowSteps: [
        "Resolve external identities and link them to Directory customers/contacts.",
        "Grant explicit portal scopes (Requester or site-scoped AccountAdmin).",
        "Manage legal hold, privacy export, redaction, and legacy import reconciliation."
      ],
      keyConcepts: [
        { term: "Legal Hold", definition: "Blocks redaction and retention mutation while active." }
      ],
      proTips: ["Communication channel accounts (WhatsApp/Email) are managed centrally in Platform Settings."],
      faqs: [{ question: "Does linking a phone number expose all company cases?", answer: "No, portal visibility requires explicit access scope." }]
    }
  }
} as const;
