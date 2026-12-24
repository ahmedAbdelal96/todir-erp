export const controlPlaneEn = {
  brand: {
    workspaceName: "TODIR Control Plane",
    operatorLabel: "Platform Operator",
    sellerPlaneBadge: "Seller Operations"
  },
  nav: {
    dashboard: "Overview",
    inquiries: "Marketing Inquiries",
    customers: "Sales & Customers",
    customerProfile: "Customer 360",
    plans: "Plans & Packages",
    trials: "Trials",
    subscriptions: "Subscriptions",
    collections: "Collections",
    operators: "Operators & Access",
    operations: "Operations & Jobs",
    alerts: "Alerts"
  },
  shell: {
    loadingSession: "Verifying seller operator session...",
    accessDeniedTitle: "Control Plane Access Denied",
    accessDeniedBody: "This account does not have TODIR operator access. Company administrator roles do not grant access to platform operations.",
    backToErp: "Return to Company Workspace",
    sessionErrorTitle: "Unable to Load Operator Session",
    sessionErrorBody: "An error occurred while verifying operator authority. Please try again.",
    mfaRequiredTitle: "Recent Multi-Factor Verification Required",
    mfaRequiredBody: "This action requires fresh MFA verification. Sign out, sign back in with your authenticator code, and try again.",
    noPermittedWorkspaceTitle: "No Enabled Workspaces",
    noPermittedWorkspaceBody: "Your operator account is active, but no Dashboard, Marketing, or Customer permissions are assigned.",
    alertsTitle: "Operator Alerts",
    alertsEmpty: "No alerts right now.",
    markAlertRead: "Mark as read",
    unreadCount: "{{count}} unread",
    openRelated: "Open"
  },
  dashboard: {
    title: "Commercial Operations Dashboard",
    subtitle: "Live summary of open prospects, marketing inquiries, active trials, subscriptions, and alerts.",
    asOfLabel: "As of",
    kpis: {
      openProspects: "Open Prospects",
      newInquiries30Days: "New Inquiries (30d)",
      activeTrials: "Active Trials",
      activeSubscriptions: "Active Subscriptions",
      blockedTenants: "Blocked Companies",
      provisioningNeedsAttention: "Provisioning Attention"
    },
    overdueTitle: "Overdue Collections by Currency",
    overdueSubtitle: "Amounts are strictly separated by currency and never aggregated across currencies.",
    noOverdue: "No overdue installments right now.",
    currencyColumn: "Currency",
    overdueAmountColumn: "Overdue Amount",
    alertsSectionTitle: "Recent Alerts & Follow-Ups",
    alertsSectionSubtitle: "New inquiry notifications and reminders scoped to your operator identity.",
    quickLinksTitle: "Quick Navigation",
    goToInquiries: "Review Marketing Inquiries",
    goToCustomers: "Manage Sales & Customers",
    loadError: "Unable to load dashboard snapshot."
  },
  inquiries: {
    title: "Marketing Inquiries Inbox",
    subtitle: "Contact, demo, and trial requests captured from the public website.",
    searchPlaceholder: "Search by name, company, email, or phone...",
    requestTypeFilter: "Request Type",
    stageFilter: "Commercial Stage",
    ownerFilter: "Assigned Operator",
    allRequestTypes: "All Request Types",
    allStages: "All Stages",
    allOwners: "All Operators",
    unassignedOnly: "Unassigned",
    columns: {
      contact: "Contact",
      company: "Company",
      requestType: "Request Type",
      stage: "Stage",
      assignedOperator: "Owner",
      duplicates: "Potential Duplicates",
      createdAt: "Received At",
      actions: "Actions"
    },
    duplicateCountBadge: "{{count}} potential match(es)",
    noDuplicates: "None",
    openCustomerAction: "Customer 360",
    quickPeekAction: "Quick Peek",
    emptyTitle: "No Matching Inquiries",
    emptyDescription: "No marketing inquiries matched the active search and filter criteria.",
    loadError: "Unable to load marketing inquiries.",
    drawerTitle: "Inquiry Details",
    noteLabel: "Inquiry Note",
    noNote: "No note attached.",
    contactInfoLabel: "Contact Details"
  },
  customers: {
    title: "Sales & Customer Management",
    subtitle: "Manage prospects, direct customers, commercial stages, ownership, and follow-up activities.",
    createAction: "Add Direct Customer",
    searchPlaceholder: "Search by name, company, email, or phone...",
    stageFilter: "Commercial Stage",
    statusFilter: "Relationship Status",
    ownerFilter: "Assigned Operator",
    allStages: "All Stages",
    allStatuses: "All Statuses",
    allOwners: "All Operators",
    columns: {
      contact: "Contact",
      company: "Company",
      source: "Acquisition Source",
      stage: "Stage",
      status: "Status",
      assignedOperator: "Owner",
      updatedAt: "Updated At",
      actions: "Actions"
    },
    openProfileAction: "Open Customer 360",
    emptyTitle: "No Matching Customers",
    emptyDescription: "Adjust your search/filters or add a new direct customer.",
    loadError: "Unable to load customers.",
    createDialog: {
      title: "Add Direct Customer",
      subtitle: "Create a customer record directly without mandatory marketing pipeline steps.",
      contactName: "Contact Name",
      companyName: "Company Name (Optional)",
      email: "Email Address",
      phone: "Phone Number",
      contactHint: "At least one contact method (email or phone) is required.",
      acquisitionSource: "Acquisition Source",
      note: "Initial Note (Optional)",
      submit: "Create Customer",
      validationRequired: "Contact name, acquisition source, and at least one contact method are required."
    }
  },
  customerProfile: {
    titleFallback: "Customer 360",
    backToList: "Back to Customers",
    inquiriesSummary: "Linked Inquiries",
    trialsSummary: "Trials",
    subscriptionsSummary: "Subscriptions",
    versionLabel: "Version",
    actions: {
      addActivity: "Log Activity / Follow-Up",
      changeStage: "Change Stage",
      assignOperator: "Assign Operator",
      convertProspect: "Convert to Customer",
      reactivateCustomer: "Reactivate Customer"
    },
    confirmConvert: {
      title: "Confirm Prospect Conversion",
      description: "Convert this prospect to an active Customer and move the stage to Agreed while preserving the same customer identity and history.",
      confirmLabel: "Convert to Customer"
    },
    confirmReactivate: {
      title: "Confirm Customer Reactivation",
      description: "Reactivate this former customer relationship while preserving the existing customer identity and history.",
      confirmLabel: "Reactivate"
    },
    sections: {
      identity: "Identity & Contact Details",
      commercialState: "Commercial State & Ownership",
      activities: "Activity & Follow-Up Timeline",
      trialsAndSubscriptions: "Trials & Subscriptions"
    },
    fields: {
      contactName: "Contact Name",
      companyName: "Company",
      email: "Email",
      phone: "Phone",
      acquisitionSource: "Acquisition Source",
      stage: "Commercial Stage",
      status: "Relationship Status",
      assignedOperator: "Responsible Operator",
      unassigned: "Unassigned",
      updatedAt: "Last Updated"
    },
    activityDialog: {
      title: "Log Activity or Follow-Up",
      typeLabel: "Activity Type",
      followUpAtLabel: "Follow-Up Date & Time",
      noteLabel: "Details & Note",
      submit: "Save Activity",
      followUpRequired: "Follow-up date and time are required when scheduling a follow-up."
    },
    stageDialog: {
      title: "Update Commercial Stage",
      stageLabel: "New Stage",
      noteLabel: "Reason or Note (Optional)",
      submit: "Save Stage"
    },
    assignDialog: {
      title: "Assign Responsible Operator",
      operatorLabel: "Operator",
      assignToMeOption: "Assign to me",
      unassignOption: "Unassign",
      noteLabel: "Assignment Note (Optional)",
      submit: "Save Assignment"
    },
    activitiesEmpty: "No activities recorded for this customer yet.",
    trialsEmpty: "No trials recorded for this customer.",
    subscriptionsEmpty: "No subscriptions recorded for this customer.",
    commercialSummaryNotice: "Review this customer's trials and subscriptions by the plan name agreed at the time, then choose the next commercial action.",
    tenantReferenceLabel: "Tenant Reference",
    transitionSummary: "{{from}} → {{to}}",
    periodLabel: "Period",
    agreedAmountLabel: "Agreed Amount",
    notFoundTitle: "Customer Not Found",
    notFoundBody: "The requested customer record does not exist or is no longer available.",
    loadError: "Unable to load customer profile.",
    commercialActions: {
      provisionCompany: "Provision Company",
      issueTrial: "Start Trial",
      issueSubscription: "Issue Direct Subscription",
      manageCollections: "Manage Collections",
      companyProvisionedNotice: "Company provisioned successfully (ready for trial or subscription issuance)."
    }
  },
  mfaDialog: {
    title: "Multi-Factor Verification Required",
    description: "Enter a recent 6-digit authenticator code to authorize this sensitive operation.",
    codeLabel: "Authenticator Code (6 digits)",
    codeInvalid: "Please enter a valid 6-digit code.",
    codeRejected: "The verification code is invalid or expired.",
    submit: "Verify & Continue"
  },
  plans: {
    searchPlaceholder: "Search by code or plan name...",
    inactiveBadge: "Inactive",
    filters: {
      all: "All",
      availability: "Availability",
      activeOnly: "Active only",
      inactiveOnly: "Inactive only",
      publishedOnly: "Published only"
    },
    title: "Plans & Packages",
    subtitle: "Manage public and private commercial packages, pricing, module grants, and immutable published versions.",
    newPlan: "New Plan",
    editPlan: "Edit Plan",
    publishPlan: "Publish Version",
    viewVersion: "View Published Version",
    publishedNotice: "Plan version published and locked as an immutable snapshot.",
    versionBadge: "v{{version}}",
    draftBadge: "Draft",
    planWithVersion: "{{name}} (v{{version}})",
    savedDraftNotice: "Draft plan saved. Publish it to make it selectable for trials and subscriptions.",
    unpublishedDraftNotice: "Local draft in progress — publish to create the first immutable version.",
    emptyTitle: "No published plans yet",
    emptyDescription: "Create a plan, configure supported modules and grants, then publish a version.",
    loadError: "Unable to load plans.",
    columns: {
      code: "Code",
      name: "Plan Name",
      visibility: "Visibility",
      price: "Price",
      period: "Billing Period",
      publishedVersion: "Published Version",
      displayOrder: "Order",
      actions: "Actions"
    },
    visibility: {
      Public: "Public (Website)",
      Private: "Private (Operator Only)"
    },
    periodUnit: {
      Day: "Day",
      Month: "Month",
      Year: "Year"
    },
    form: {
      code: "Plan Code",
      nameEn: "English Name",
      nameAr: "Arabic Name",
      descriptionEn: "English Description",
      descriptionAr: "Arabic Description",
      visibility: "Visibility",
      displayOrder: "Display Order",
      active: "Commercially Active",
      price: "Price",
      currencyCode: "Currency (ISO)",
      periodUnit: "Period Unit",
      periodCount: "Period Count",
      modulesLabel: "Included Modules",
      modulesHint: "Hard module dependencies are added automatically when a dependent module is selected.",
      featuresLabel: "Feature Grants (comma-separated, optional)",
      usersLimitLabel: "Users Limit (optional; currently supported limit: users)",
      submitCreate: "Save Draft",
      submitSave: "Save Changes",
      requiredModuleError: "Select at least one module, feature, or limit grant."
    },
    versionModal: {
      title: "Published Version #{{version}}",
      grantsTitle: "Granted Modules, Features & Limits",
      grantType: {
        Module: "Module",
        Feature: "Feature",
        Limit: "Limit"
      },
      createdAt: "Published At",
      immutableNote: "This published snapshot is immutable and unaffected by future draft edits."
    },
    publishConfirm: {
      title: "Publish Plan Version",
      body: "Publishing creates an immutable version snapshot available for trials and subscriptions.",
      confirm: "Publish Now"
    }
  },
  provisioning: {
    title: "Provision Customer Company",
    subtitle: "Create the tenant, legal entity, initial branch, and first administrator account.",
    trialWorkspaceRequired: "Provision the customer's company workspace before starting a trial.",
    subscriptionWorkspaceRequired: "Provision the customer's company workspace before issuing a subscription.",
    fields: {
      tenantSlug: "Company Slug",
      tenantName: "Company Name",
      loginDomain: "Login Domain",
      legalName: "Legal Entity Name",
      countryCode: "Country Code (ISO-2)",
      currencyCode: "Base Currency (ISO-3)",
      timeZone: "Time Zone",
      locale: "Default Locale",
      branchCode: "Branch Code",
      branchName: "Branch Name",
      administratorName: "First Administrator Name",
      administratorEmailPrefix: "Admin Email Prefix (before @)"
    },
    submit: "Start Provisioning",
    retry: "Retry Provisioning",
    resetCredential: "Reset Administrator Credential",
    statusLabel: "Provisioning Status",
    stepsLabel: "Execution Steps",
    oneTimePasswordTitle: "One-Time Temporary Password",
    oneTimePasswordWarning: "Copy and deliver this password securely now. It will never be shown again on status reads.",
    hidePassword: "Hide Password",
    readyBanner: "Company is ready for trial or subscription issuance.",
    stepNames: {
      TenantOrganization: "Tenant Organization & Branch",
      InitialAdministrator: "Initial Administrator"
    },
    statusNames: {
      Requested: "Requested",
      Provisioning: "Provisioning",
      Ready: "Ready",
      FailedRecoverable: "Recoverable Failure"
    }
  },
  trials: {
    title: "Trials Management",
    subtitle: "Configure default trial duration, issue customer trials, extend, end, or convert to paid subscriptions.",
    settingsTitle: "Default Trial Duration Settings",
    defaultDaysLabel: "Default Duration (Days)",
    defaultDaysNotSet: "No default duration configured yet; set it in Trial Settings.",
    saveSettings: "Save Settings",
    issueTrial: "Start New Trial",
    allStatuses: "All Statuses",
    emptyTitle: "No matching trials",
    emptyDescription: "Start a trial for a provisioned customer from Customer 360 or here.",
    loadError: "Unable to load trials.",
    columns: {
      customer: "Customer",
      plan: "Plan / Version",
      period: "Period",
      status: "Status",
      actions: "Actions"
    },
    actions: {
      extend: "Extend",
      end: "End",
      convert: "Convert to Paid"
    },
    form: {
      customer: "Customer",
      tenantId: "Tenant ID",
      plan: "Published Plan",
      startsAt: "Starts At",
      expiresAt: "Expires At",
      overrideUsersLimit: "Override Users Limit (Optional)",
      submitIssue: "Activate Trial"
    },
    extendModal: {
      title: "Extend Trial",
      newExpiresAt: "New Expiry Date",
      reason: "Extension Reason",
      submit: "Save Extension"
    },
    endModal: {
      title: "End Trial",
      reason: "Termination Reason",
      submit: "Confirm End Trial"
    },
    convertModal: {
      title: "Convert Trial to Paid Subscription",
      agreedAmount: "Agreed Amount",
      currencyCode: "Currency",
      periodUnit: "Period Unit",
      periodCount: "Period Count",
      startsAt: "Subscription Start",
      validUntil: "Subscription End",
      submit: "Confirm Conversion"
    }
  },
  subscriptions: {
    title: "Subscriptions Management",
    subtitle: "Issue direct paid subscriptions, schedule renewals, amend plans, suspend, or reinstate.",
    issueSubscription: "Issue Direct Subscription",
    allStatuses: "All Statuses",
    emptyTitle: "No matching subscriptions",
    emptyDescription: "Issue a direct subscription or convert an active trial.",
    loadError: "Unable to load subscriptions.",
    columns: {
      customer: "Customer",
      plan: "Plan / Version",
      period: "Current Term",
      amount: "Agreed Amount",
      nextRenewal: "Scheduled Renewal",
      status: "Status",
      actions: "Actions"
    },
    actions: {
      renew: "Renew",
      amend: "Amend Agreement",
      suspend: "Suspend",
      reinstate: "Reinstate",
      end: "End",
      collections: "Collections"
    },
    form: {
      customer: "Customer",
      tenantId: "Tenant ID",
      plan: "Published Plan",
      startsAt: "Starts At",
      validUntil: "Valid Until",
      agreedAmount: "Agreed Amount",
      currencyCode: "Currency",
      periodUnit: "Period Unit",
      periodCount: "Period Count",
      submitIssue: "Issue Subscription"
    },
    renewModal: {
      title: "Renew Subscription",
      hint: "For early renewal of an active subscription, start on or after the current term expiry without interrupting active access.",
      startsAt: "Renewal Starts At",
      validUntil: "Renewal Valid Until",
      agreedAmount: "Agreed Renewal Amount",
      reason: "Renewal Reason",
      submit: "Save Renewal"
    },
    amendModal: {
      title: "Amend Subscription Agreement",
      plan: "New Published Plan",
      agreedAmount: "New Agreed Amount",
      reason: "Amendment Reason",
      submit: "Save Amendment"
    },
    transitionModal: {
      suspendTitle: "Suspend Subscription",
      reinstateTitle: "Reinstate Subscription",
      endTitle: "End Subscription",
      reason: "Reason",
      submit: "Confirm Action"
    }
  },
  collections: {
    title: "Commercial Collections & Reminders",
    subtitle: "Track currency-separated balances, installment schedules, manual receipts, audited reversals, and reminder policy.",
    allStatuses: "All Statuses",
    dueBeforeLabel: "Due Before",
    currencyFilterLabel: "Currency Filter",
    reminderPolicyBtn: "Reminder Policy",
    emptyTitle: "No matching collection items",
    emptyDescription: "Active, scheduled, and expired subscriptions with balances will appear here.",
    loadError: "Unable to load collections.",
    columns: {
      customer: "Customer",
      plan: "Plan",
      agreed: "Agreed",
      collected: "Collected",
      outstanding: "Outstanding",
      dueAt: "Next Due",
      status: "Collection Status",
      actions: "Actions"
    },
    status: {
      Due: "Due",
      PartiallyPaid: "Partially Paid",
      Paid: "Paid",
      Overdue: "Overdue"
    },
    paymentMethod: {
      Cash: "Cash",
      BankTransfer: "Bank Transfer",
      Card: "Card",
      Other: "Other"
    },
    receiptStatus: {
      Received: "Received",
      Reversed: "Reversed"
    },
    detail: {
      title: "Subscription Collection Detail",
      installmentsTitle: "Installment Schedule",
      receiptsTitle: "Receipt History",
      noInstallments: "No installment schedule created for this subscription yet.",
      noReceipts: "No receipts recorded yet.",
      createScheduleBtn: "Create Installment Schedule",
      amendScheduleBtn: "Amend Unpaid Installments",
      recordReceiptBtn: "Record Receipt",
      reverseReceiptBtn: "Reverse Receipt",
      sequenceCol: "#",
      dueAtCol: "Due Date",
      amountCol: "Amount",
      paidCol: "Paid",
      methodCol: "Method",
      referenceCol: "Reference",
      receivedAtCol: "Received At",
      scheduleForm: {
        title: "Create Installment Schedule",
        countLabel: "Installment Count",
        addRow: "Add Installment",
        submit: "Save Schedule",
        sumHint: "Installment amounts must equal the agreement total ({{agreed}} {{currency}})."
      },
      amendForm: {
        title: "Amend Remaining Installments",
        hint: "Fully paid installments remain immutable; adjusted installments must equal the remaining balance ({{remaining}} {{currency}}).",
        reason: "Amendment Reason",
        submit: "Save Amendment"
      },
      receiptForm: {
        title: "Record Collection Receipt",
        amount: "Received Amount",
        receivedAt: "Received At",
        method: "Payment Method",
        reference: "Reference (Optional)",
        note: "Note (Optional)",
        allocationsTitle: "Allocate to Installments (Optional)",
        submit: "Record Receipt"
      },
      reverseForm: {
        title: "Reverse Receipt",
        warning: "The original receipt remains in history as Reversed and installment paid balances are recalculated.",
        reason: "Reversal Reason",
        submit: "Confirm Reversal"
      }
    },
    reminderPolicy: {
      title: "Collection Reminder Policy",
      description: "Send in-app alerts to authorized operators before installment due dates.",
      daysLabel: "Reminder Days Before Due (comma-separated, e.g. 7, 3, 0)",
      recipientsLabel: "Authorized Recipient Operators",
      reasonLabel: "Update Reason",
      submit: "Save Policy"
    }
  },
  enums: {
    requestType: {
      Contact: "Contact Request",
      Demo: "Demo Request",
      Trial: "Trial Request"
    },
    stage: {
      New: "New",
      FollowingUp: "Following Up",
      Interested: "Interested",
      Negotiating: "Negotiating",
      Agreed: "Agreed",
      FollowUpLater: "Follow Up Later",
      ClosedLost: "Closed / Not Agreed"
    },
    status: {
      Prospect: "Prospect",
      Customer: "Customer",
      FormerCustomer: "Former Customer"
    },
    activityType: {
      Note: "Note",
      Call: "Phone Call",
      DemoScheduled: "Demo Scheduled",
      FollowUpScheduled: "Follow-Up Scheduled",
      StageChanged: "Stage Changed",
      AssignmentChanged: "Assignment Changed",
      Converted: "Converted to Customer",
      Reactivated: "Reactivated"
    },
    source: {
      Website: "Website",
      Direct: "Direct",
      Referral: "Referral",
      Partner: "Partner",
      Outbound: "Outbound"
    },
    termStatus: {
      Active: "Active",
      Expired: "Expired",
      Ended: "Ended",
      Suspended: "Suspended",
      Scheduled: "Scheduled",
      Converted: "Converted"
    },
    alertMessage: {
      "control_plane.alert.new_inquiry": "New public website inquiry received",
      "control_plane.alert.collection_reminder": "Collection installment reminder",
      "control_plane.alert.trial_expiring": "Trial expiring soon",
      "control_plane.alert.subscription_expiring": "Subscription expiring soon",
      "control_plane.alert.trial_expired": "Trial expired",
      "control_plane.alert.subscription_expired": "Subscription expired",
      "control_plane.alert.customer_follow_up_due": "Customer follow-up due",
      "control_plane.alert.action_required": "Operator action required"
    }
  },
  errors: {
    versionConflict: "This record was updated by another operator. The latest version has been loaded; please review and try again.",
    contactRequired: "Please provide at least an email address or phone number.",
    contactConflict: "A customer with matching contact details already exists.",
    emailInvalid: "The email address format is invalid.",
    phoneInvalid: "The phone number format is invalid.",
    operatorNotFound: "The selected operator is inactive or not found.",
    notProspect: "This record cannot be converted because its status is not Prospect.",
    notFormerCustomer: "This record cannot be reactivated because its status is not Former Customer.",
    activityInvalid: "Activity details are incomplete or invalid.",
    forbidden: "You do not have permission to perform this action.",
    mfaStepUpRequired: "This action requires recent multi-factor authentication.",
    planCodeExists: "This plan code is already in use.",
    planRequestInvalid: "Please verify the plan details and select at least one module, feature, or limit.",
    planDependencyMissing: "A selected module requires its hard dependencies to be included in the plan.",
    limitNotSupported: "Only the users limit is currently supported on plans.",
    planModuleInvalid: "One or more selected modules are unknown or not purchasable.",
    contractRequestInvalid: "Contract dates, fields, or idempotency key are invalid.",
    subscriptionRequestInvalid: "Subscription details or transition state are invalid.",
    subscriptionAlreadyCurrent: "An active or scheduled subscription already exists for this company.",
    subscriptionRenewalConflict: "Renewal period cannot overlap the active term, or the record version changed.",
    installmentScheduleExists: "An installment schedule already exists for this subscription.",
    installmentSumMismatch: "Installment amounts must equal the required agreement or remaining balance.",
    installmentScheduleInvalid: "Installment dates or amounts are invalid (dates must be in ascending order).",
    installmentAllocationConflict: "Allocated amount exceeds the installment remaining balance.",
    receiptInvalid: "Receipt amount, currency, or subscription status does not permit recording.",
    reminderPolicyInvalid: "Reminder days, recipients, or reason are invalid.",
    provisioningRequestInvalid: "Please check company details, time zone, locale, and administrator email prefix.",
    provisioningBusinessConflict: "The company slug or login domain is already in use.",
    provisioningRecoveryUnavailable: "Provisioning recovery or credential reset is not available in the current state.",
    customerProvisioningExists: "A provisioning operation already exists for this customer.",
    supportApprovalConflict: "Approval failed because the grant changed, expired, or requires a separate approver.",
    operatorRequestInvalid: "Operator permission update or reason is invalid.",
    lastOperatorAdminProtected: "Cannot suspend, revoke, or strip management permission from the last active operator administrator.",
    exportStorageUnavailable: "Private export file storage is currently unavailable.",
    exportRequestInvalid: "Export request is invalid or conflicts with a previous request key.",
    idempotencyConflict: "This idempotency key was already used with a different payload.",
    generic: "The operation could not be completed. Please review your input and try again."
  },
  mfa: {
    verifyAction: "Verify MFA Code"
  },
  companyAdmin: {
    title: "Company & Access Administration",
    subtitle: "Provisioned company status, credential recovery, administrative block, and commercial offboarding.",
    companyLabel: "Provisioned Company",
    commercialAccessLabel: "Commercial & Access State",
    agreementActive: "Active Trial or Subscription",
    agreementNone: "No Active Agreement",
    accessAllowed: "Access Allowed",
    accessBlocked: "Administratively Blocked",
    restrictionLoadError: "Unable to load company access restriction state.",
    notProvisionedTitle: "Company Not Provisioned Yet",
    notProvisionedBody: "Provision a company first to manage setup readiness, support access, and administrative restrictions.",
    retrySuccess: "Provisioning retry completed.",
    blockAccessAction: "Block Company Access",
    restoreAccessAction: "Restore Company Access",
    blockDialogTitle: "Confirm Administrative Access Block",
    blockDialogBody: "Blocking company access immediately revokes all active web/mobile sessions and active support access grants.",
    restoreDialogTitle: "Confirm Access Restoration",
    restoreDialogBody: "Restoring clears the explicit administrative block only; it does not renew expired terms or reinstate revoked support grants.",
    reasonLabel: "Reason (required)",
    reasonRequired: "Please provide a clear reason for this action.",
    blockSuccess: "Company access blocked (revoked {{webCount}} web, {{mobileCount}} mobile sessions, and {{supportCount}} support grants).",
    restoreSuccess: "Administrative access restriction cleared.",
    offboardAction: "Offboard Customer",
    offboardDialogTitle: "Non-Destructive Commercial Offboarding",
    offboardWarningTitle: "Retains Tenant Business Data",
    offboardWarningBody: "Marks the customer as Former Customer, blocks tenant access, and revokes active sessions and support grants while retaining company data.",
    offboardSuccess: "Customer offboarded and company access restricted.",
    reactivationNoticeTitle: "Administrative Block Remains Active",
    reactivationNoticeBody: "Commercial reactivation does not automatically restore company access; use Restore Company Access explicitly."
  },
  setupReadiness: {
    title: "Setup Readiness & Owner Handoffs",
    subtitle: "Authoritative readiness across Platform, Identity, and operational ERP modules.",
    loadError: "Unable to load company setup readiness.",
    emptyTitle: "No Readiness Data Available",
    emptyDescription: "Readiness details appear once the company legal entity is provisioned.",
    ownerBoundaryTitle: "Owner Module Handoff Boundary",
    ownerBoundaryBody: "Setup and opening-balance imports are executed by the authorized tenant administrator inside the company ERP workspace, never from the seller plane.",
    entityHeading: "Legal Entity #{{index}} — {{company}}",
    entitlementsHeading: "Signed Commercial Entitlement & Modules",
    entitlementValid: "Valid Signed Entitlement",
    entitlementInvalid: "Invalid or Expired Entitlement",
    snapshotVersion: "Snapshot #{{version}}",
    validUntil: "Valid until",
    grantedModules: "Granted Modules",
    noEntitlement: "No verified entitlement snapshot recorded yet.",
    platformFacts: {
      company: "Organization, Entity & Branch",
      identityMembership: "Active Memberships",
      identity: "First Administrator Credential",
      numbering: "Document Numbering",
      platformSettings: "Platform Settings"
    },
    owners: {
      ledger: "General Ledger",
      finbase: "Currency & Finance Base",
      directory: "Directory (Parties)",
      catalog: "Catalog (Products & UoM)",
      inventory: "Inventory & Warehouses",
      banking: "Banking & Treasury"
    },
    handoffs: { ledger: "Accounting — ledger setup", finbase: "Finance Base — currencies", directory: "Directory — party import", catalog: "Catalog — product import", inventory: "Inventory — warehouses and opening balances", banking: "Banking — accounts and cashboxes" },
    applicability: {
      Required: "Required",
      Optional: "Optional",
      NotApplicable: "Not Applicable"
    },
    status: {
      RequiredComplete: "Complete",
      RequiredIncomplete: "Incomplete",
      Optional: "Optional",
      NotApplicable: "Not Applicable",
      Unavailable: "Unavailable",
      Active: "Active",
      AwaitingGoLive: "Awaiting Go-Live",
      Provisioning: "Provisioning",
      Failed: "Failed",
      Disabled: "Disabled"
    },
    missingCodes: {
      administrator_credential_setup: "Initial administrator credential setup is pending",
      administrator_initial_password_pending: "Administrator initial password change pending"
    },
    columns: {
      owner: "Owner Module",
      applicability: "Applicability",
      status: "Status",
      configuredCount: "Configured Records",
      missing: "Missing Facts",
      handoff: "Customer workspace"
    },
    moduleColumns: {
      module: "Module",
      scope: "Scope",
      status: "Status"
    }
  },
  supportAccess: {
    title: "Controlled Support Access",
    subtitle: "Time-bounded (max 4 hours) access grants to read customer support cases and customer-visible messages only.",
    requestAction: "Request Support Access",
    requestDialogTitle: "Request Time-Bounded Support Access",
    requestDialogBody: "Grants read access to customer-visible support cases and messages only after separate operator approval and fresh MFA.",
    durationLabel: "Requested Duration",
    hoursOption: "{{count}} hour(s)",
    requestSuccess: "Support access request submitted for separate operator approval.",
    approveAction: "Approve",
    approveSuccess: "Support access grant approved.",
    revokeAction: "Revoke Now",
    revokeSuccess: "Support access grant revoked immediately.",
    viewCasesAction: "View Cases",
    otherOperator: "Another Operator",
    loadError: "Unable to load support access grants.",
    emptyTitle: "No Support Access Grants",
    emptyDescription: "Request a time-bounded grant when authorized support case review is needed.",
    casesTitle: "Authorized Support Cases",
    mfaRequiredForCases: "Fresh multi-factor verification is required to view support cases.",
    casesEmptyTitle: "No Support Cases",
    casesEmptyDescription: "No support cases are recorded for this company.",
    caseDetailTitle: "Support Case Details",
    customerVisibleOnlyTitle: "Restricted Read Scope",
    customerVisibleOnlyBody: "Only customer-visible messages are displayed; internal company notes remain hidden.",
    viewCaseDetails: "View Messages",
    messagesEmptyTitle: "No Customer-Visible Messages",
    messagesEmptyDescription: "No customer-visible messages have been posted on this case.",
    columns: {
      requester: "Requester",
      reason: "Reason",
      status: "Status",
      expiresAt: "Expires At",
      actions: "Actions"
    },
    caseColumns: {
      number: "Case #",
      subject: "Subject",
      status: "Status",
      priority: "Priority",
      updatedAt: "Updated"
    },
    status: {
      Requested: "Pending Approval",
      Approved: "Approved",
      Active: "Active",
      Expired: "Expired",
      Revoked: "Revoked"
    }
  },
  operators: {
    title: "Seller Operators & Permissions",
    subtitle: "Manage TODIR operators, their status, and permissions.",
    searchPlaceholder: "Search by name or email...",
    allStatuses: "All Statuses",
    loadError: "Unable to load operator directory.",
    emptyTitle: "No Matching Operators",
    emptyDescription: "Try adjusting your search or status filter.",
    manageAction: "Manage Permissions",
    editDialogTitle: "Manage Operator Permissions & Status",
    permissionsLabel: "Operator Permissions",
    permissionsCountBadge: "{{count}} permissions",
    updatedNotice: "Operator permissions and status updated with audit trail.",
    createAction: "Add Operator",
    createDialogTitle: "Add a TODIR Operator",
    createRequired: "Enter the name and email username, then choose at least one permission.",
    newNameLabel: "Employee Name",
    emailPrefixLabel: "Email username before @",
    createAuditReason: "Add a TODIR operator",
    createdTitle: "New Operator Sign-In Details",
    createdNotice: "The account and permissions are ready. Share the temporary password securely; it appears here only once.",
    pendingAssignment: "The account was created, but permissions are pending. Retry before sharing sign-in details.",
    temporaryPasswordLabel: "Temporary Password",
    showPassword: "Show Password",
    hidePassword: "Hide Password",
    linkAction: "Link existing employee",
    linkTitle: "Link an existing platform employee",
    linkDescription: "Choose an existing employee account that has not received platform permissions. Only accounts belonging to the platform's own company are listed.",
    linkChooseAnother: "Choose another employee",
    linkLoadError: "Unable to load employee accounts.",
    linkEmpty: "No unassigned employee accounts found.",
    retryAssignment: "Retry Permission Grant",
    history: {
      action: "Administrative history", title: "Operator administrative history", loadError: "Unable to load administrative history.", empty: "No administrative changes recorded yet.",
      event: "Action", actor: "Administrator", target: "Employee", time: "Date and time", change: "Change", reason: "Reason", permissions: "permissions",
      permissionAdded: "Added", permissionRemoved: "Removed",
      actions: { Granted: "Access granted", PermissionsChanged: "Permissions changed", Revoked: "Access revoked", Reactivated: "Access restored" }
    },
    columns: {
      name: "Name",
      email: "Email",
      operatorStatus: "Operator Status",
      permissionsCount: "Permissions",
      actions: "Actions"
    },
    status: {
      Active: "Active",
      Suspended: "Suspended",
      Revoked: "Revoked"
    },
    permissionLabels: {
      "control_plane.dashboard.read": "View Overview Dashboard",
      "control_plane.inquiry.read": "View Marketing Inquiries",
      "control_plane.customer.read": "View Customers",
      "control_plane.customer.create": "Create Customers",
      "control_plane.customer.manage": "Manage Customer Stage & Activities",
      "control_plane.customer.assign": "Assign Customer Owner",
      "control_plane.plan.read": "View Plans",
      "control_plane.plan.manage": "Create & Edit Plans",
      "control_plane.plan.publish": "Publish Plans",
      "control_plane.trial.manage": "Manage Trials",
      "control_plane.subscription.read": "View Subscriptions",
      "control_plane.subscription.manage": "Manage Subscriptions",
      "control_plane.collection.read": "View Collections",
      "control_plane.collection.manage": "Manage Installments & Receipts",
      "control_plane.collection.correct": "Reverse Receipts",
      "control_plane.provisioning.read": "View Provisioning & Readiness",
      "control_plane.provisioning.create": "Provision New Companies",
      "control_plane.provisioning.retry": "Retry Provisioning & Reset Credentials",
      "control_plane.support.read": "Controlled Support Case Access",
      "control_plane.access.restrict": "Block Access & Offboard",
      "control_plane.access.restore": "Restore Company Access",
      "control_plane.operations.read": "View Operations & Job Status",
      "control_plane.operator.manage": "Manage Operators & Approve Support"
    }
  },
  alertsPage: {
    title: "Operator Notifications & Alerts",
    subtitle: "Unread alerts: {{count}}",
    loadError: "Unable to load operator alerts.",
    emptyTitle: "No Alerts",
    emptyDescription: "New inquiries, collection reminders, and expiry alerts will appear here.",
    statusRead: "Read",
    statusUnread: "Unread",
    openRecord: "Open Record",
    markRead: "Mark as Read",
    columns: {
      message: "Alert",
      status: "Status",
      createdAt: "Created",
      actions: "Actions"
    }
  },
  operationsPage: {
    title: "Scheduled Operations & Jobs",
    subtitle: "Monitor the expiry catch-up job and operational notifications.",
    expiryJobTitle: "Expiry Catch-Up Job",
    loadError: "Unable to load job status.",
    emptyTitle: "No Job Runs Recorded Yet",
    emptyDescription: "The background Worker has not recorded an expiry job run yet.",
    openAlertsLink: "View All Operator Alerts",
    openCollectionsPolicyLink: "Manage Collection Reminder Policy",
    fields: {
      status: "Current Status",
      lastStartedAt: "Last Started",
      lastSucceededAt: "Last Succeeded",
      consecutiveFailures: "Consecutive Failures",
      lastFailure: "Last Failure Code"
    },
    status: {
      Succeeded: "Succeeded",
      Completed: "Completed",
      Idle: "Idle",
      Running: "Running",
      Failed: "Failed"
    }
  },
  expiredTenant: {
    title: "Company Administrator Portal — Subscription Expired",
    subtitle: "Restricted access for the designated company administrator to view commercial status and request an authorized partial export.",
    restrictedNoticeTitle: "Operational ERP Access Suspended Pending Renewal",
    restrictedNoticeBody: "This restricted portal permits viewing your subscription status, updating company contact details, and requesting a limited partial export only.",
    subscriptionTitle: "Subscription / Trial Status",
    planLabel: "Plan",
    statusLabel: "Status",
    validUntilLabel: "Expired On",
    agreedAmountLabel: "Agreed Amount",
    contactTitle: "Company Contact Details",
    companyNameLabel: "Company Name",
    contactNameLabel: "Contact Name",
    emailLabel: "Email",
    phoneLabel: "Phone",
    editContactAction: "Edit Contact Details",
    exportTitle: "Limited Data Export (Partial Archive)",
    requestExportAction: "Request Partial Export",
    retryExportAction: "Retry Export",
    newExportAction: "Request New Export",
    exportPending: "Your request is saved. You can leave this page and return while the archive is prepared.",
    exportFailedMessage: "The export could not be prepared. Please retry or contact support.",
    downloadExportAction: "Download ZIP Archive",
    requestedAt: "Requested At",
    partialExportWarningTitle: "Partial Archive — Not a Complete Company Export",
    partialExportWarningBody: "The archive includes the datasets listed below. A partial archive does not include every record or attachment owned by the company; inspect its coverage before relying on it.",
    exportStatus: {
      Queued: "Queued",
      Requested: "Queued",
      Revoked: "Revoked",
      Running: "Running",
      Partial: "Partial Archive Ready",
      Completed: "Archive Ready",
      Failed: "Export Failed"
    },
    coverageStatus: {
      Included: "Included",
      Unavailable: "Unavailable / Not Included",
      Failed: "Failed"
    },
    coverageColumns: {
      dataset: "Dataset",
      module: "Owner Module",
      status: "Coverage",
      records: "Records"
    }
  }
} as const;
