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
    customerProfile: "Customer 360"
  },
  shell: {
    loadingSession: "Verifying seller operator session...",
    accessDeniedTitle: "Control Plane Access Denied",
    accessDeniedBody: "This account does not hold DevSphereX operator authority. Tenant ERP administrator roles do not grant access to the seller Control Plane.",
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
      trialsAndSubscriptions: "Trials & Subscriptions (Read-Only)"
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
    readOnlySummaryNotice: "Full trial and subscription management belongs to the next release stage; read-only summaries are shown here.",
    tenantReferenceLabel: "Tenant Reference",
    transitionSummary: "{{from}} → {{to}}",
    periodLabel: "Period",
    agreedAmountLabel: "Agreed Amount",
    notFoundTitle: "Customer Not Found",
    notFoundBody: "The requested customer record does not exist or is no longer available.",
    loadError: "Unable to load customer profile."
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
      Scheduled: "Scheduled"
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
    generic: "The operation could not be completed. Please review your input and try again."
  }
} as const;
