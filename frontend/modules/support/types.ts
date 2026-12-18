export type SupportCaseStatus = "New" | "Open" | "Resolved" | "Closed" | "Cancelled" | "Merged";
export type SupportPriority = "Low" | "Normal" | "High" | "Urgent";
export type SupportSeverity = "Minor" | "Normal" | "Major" | "Critical";
export type SupportChannel = "Manual" | "Email" | "WhatsApp" | "Phone" | "Portal" | "Chat";
export type SupportMessageVisibility = "Customer" | "Internal";

export interface SupportCaseSummary {
  readonly id: string;
  readonly number: string;
  readonly customerPartyId?: string | null;
  readonly subject: string;
  readonly status: SupportCaseStatus;
  readonly priority: SupportPriority;
  readonly severity: SupportSeverity;
  readonly channel: SupportChannel;
  readonly assignedAgentId?: string | null;
  readonly createdAt: string;
  readonly updatedAt: string;
  readonly customerDisplayName?: string | null;
}

export interface SupportCaseListView {
  readonly items: readonly SupportCaseSummary[];
  readonly total: number;
}

export interface SupportWorkItemView {
  readonly caseId: string;
  readonly caseReference: string;
  readonly title: string;
  readonly status: string;
  readonly priority: string;
  readonly severity: string;
  readonly queueId?: string | null;
  readonly dueAt?: string | null;
  readonly reason?: string | null;
  readonly nextAction: string;
  readonly queueName?: string | null;
  readonly assignedAgentName?: string | null;
}

export interface SupportWorkPage {
  readonly items: readonly SupportWorkItemView[];
  readonly nextCursor?: string | null;
}

export interface SupportWorkQueueView {
  readonly id: string;
  readonly name: string;
}

export interface SupportMessageView {
  readonly id: string;
  readonly visibility: SupportMessageVisibility;
  readonly authorType: string;
  readonly authorId?: string | null;
  readonly text: string;
  readonly createdAt: string;
}

export interface SupportCaseMetadata {
  readonly legalEntityId: string;
  readonly requesterContactId?: string | null;
  readonly categoryId?: string | null;
  readonly waitingOn?: string | null;
  readonly resolutionCode?: string | null;
  readonly resolutionNotes?: string | null;
  readonly publicResolution?: string | null;
  readonly assignedQueueId?: string | null;
  readonly siteId?: string | null;
  readonly requesterExternalIdentityId?: string | null;
  readonly requesterContactName?: string | null;
  readonly assignedAgentName?: string | null;
}

export interface SupportCaseDetails {
  readonly case: SupportCaseSummary;
  readonly messages: readonly SupportMessageView[];
  readonly metadata?: SupportCaseMetadata | null;
}

export interface CreateSupportCaseRequest {
  readonly legalEntityId: string;
  readonly customerPartyId?: string | null;
  readonly requesterContactId?: string | null;
  readonly subject: string;
  readonly description: string;
  readonly channel: SupportChannel;
  readonly priority?: SupportPriority;
  readonly severity?: SupportSeverity;
}

export interface ChangeSupportStatusRequest {
  readonly status: SupportCaseStatus;
  readonly reason?: string | null;
  readonly waitingOn?: string | null;
  readonly resolutionCode?: string | null;
  readonly resolutionNotes?: string | null;
  readonly publicResolution?: string | null;
}

export interface TriageSupportCaseRequest {
  readonly categoryId?: string | null;
  readonly priority: SupportPriority;
  readonly severity: SupportSeverity;
  readonly reason?: string | null;
}

export interface SupportCategoryView {
  readonly id: string;
  readonly code: string;
  readonly nameAr: string;
  readonly nameEn: string;
}

export interface SupportStateHistoryView {
  readonly id: string;
  readonly fromStatus?: string | null;
  readonly toStatus: string;
  readonly reason?: string | null;
  readonly actorId?: string | null;
  readonly occurredAt: string;
}

export interface CaseReferenceView {
  readonly id: string;
  readonly sourceModule: string;
  readonly sourceType: string;
  readonly sourceId: string;
  readonly referenceLabel?: string | null;
  readonly createdAt: string;
}

export interface PhoneInteractionView {
  readonly id: string;
  readonly direction: string;
  readonly phoneNumber: string;
  readonly startedAt: string;
  readonly durationSeconds?: number | null;
  readonly outcome?: string | null;
  readonly notes?: string | null;
  readonly createdAt: string;
}

export interface HandoffView {
  readonly id: string;
  readonly targetCapability: string;
  readonly requestType: string;
  readonly state: string;
  readonly linkedObjectType?: string | null;
  readonly linkedObjectId?: string | null;
  readonly createdAt: string;
  readonly lastError?: string | null;
  readonly ownerReference?: string | null;
  readonly ownerStatus?: string | null;
}

export interface EscalationView {
  readonly id: string;
  readonly caseId: string;
  readonly escalationType: string;
  readonly reason: string;
  readonly trigger: string;
  readonly ownerAgentId?: string | null;
  readonly status: string;
  readonly createdBy: string;
  readonly createdAt: string;
  readonly resolvedAt?: string | null;
}

export interface SupportCaseRelationView {
  readonly id: string;
  readonly sourceCaseId: string;
  readonly targetCaseId: string;
  readonly relationType: string;
  readonly reason: string;
  readonly createdAt: string;
}

export interface SupportQueueView {
  readonly id: string;
  readonly name: string;
  readonly teamId?: string | null;
  readonly status: string;
  readonly openWorkCount: number;
}

export interface SupportRoutingDecisionView {
  readonly id: string;
  readonly caseId: string;
  readonly queueId?: string | null;
  readonly agentId?: string | null;
  readonly routingMethod: string;
  readonly explanation: string;
  readonly committed: boolean;
}

export interface SupportRoutingRuleView {
  readonly id: string;
  readonly name: string;
  readonly priority: number;
  readonly targetQueueId?: string | null;
  readonly assignmentMode: string;
  readonly status: string;
}

export interface SupportPresenceView {
  readonly agentId: string;
  readonly presence: string;
  readonly capacityOverride?: number | null;
  readonly changedAt: string;
}

export interface SupportCaseSlaView {
  readonly id: string;
  readonly caseId: string;
  readonly policyVersionId: string;
  readonly firstResponseDueAt?: string | null;
  readonly nextResponseDueAt?: string | null;
  readonly resolutionDueAt: string;
  readonly firstResponseAt?: string | null;
  readonly resolutionAt?: string | null;
  readonly firstResponseBreached: boolean;
  readonly resolutionBreached: boolean;
  readonly pausedSeconds: number;
}

export interface SupportSlaRiskView {
  readonly caseId: string;
  readonly slaId: string;
  readonly firstResponseDueAt?: string | null;
  readonly resolutionDueAt: string;
  readonly firstResponseBreached: boolean;
  readonly resolutionBreached: boolean;
  readonly caseNumber?: string | null;
  readonly subject?: string | null;
}

export interface SupportSlaMonitorView {
  readonly firstResponseBreaches: number;
  readonly resolutionBreaches: number;
}

export interface SupportSlaPolicyView {
  readonly id: string;
  readonly name: string;
  readonly priority?: string | null;
  readonly severity?: string | null;
  readonly channel?: string | null;
  readonly firstResponseTargetSeconds?: number | null;
  readonly resolutionTargetSeconds: number;
  readonly pausePolicy: string;
  readonly status: string;
}

export interface KnowledgeArticleView {
  readonly id: string;
  readonly slug: string;
  readonly title: string;
  readonly locale: string;
  readonly categoryId?: string | null;
  readonly rank: number;
}

export interface KnowledgeArticleAdminView {
  readonly id: string;
  readonly slug: string;
  readonly title: string;
  readonly locale: string;
  readonly status: string;
  readonly categoryId?: string | null;
  readonly updatedAt: string;
}

export interface KnowledgeVersionView {
  readonly id: string;
  readonly articleId: string;
  readonly versionNumber: number;
  readonly title: string;
  readonly body: string;
  readonly locale: string;
  readonly status: string;
  readonly createdBy: string;
  readonly createdAt: string;
  readonly reviewedBy?: string | null;
  readonly reviewedAt?: string | null;
  readonly publishedAt?: string | null;
}

export interface ReplyTemplateView {
  readonly id: string;
  readonly code: string;
  readonly locale: string;
  readonly name: string;
  readonly body: string;
  readonly status: string;
  readonly updatedAt: string;
}

export interface KnownIssueView {
  readonly id: string;
  readonly code: string;
  readonly title: string;
  readonly description: string;
  readonly status: string;
  readonly workaround?: string | null;
  readonly knowledgeArticleId?: string | null;
  readonly updatedAt: string;
}

export interface ExternalIdentityView {
  readonly id: string;
  readonly channel: string;
  readonly normalizedAddress: string;
  readonly displayName?: string | null;
  readonly verificationState: string;
  readonly linkedContactId?: string | null;
  readonly linkedPartyId?: string | null;
  readonly createdAt: string;
}

export interface PortalAccessScopeView {
  readonly id: string;
  readonly externalIdentityId: string;
  readonly partyId: string;
  readonly role: string;
  readonly siteId?: string | null;
  readonly active: boolean;
  readonly grantedAt: string;
}

export interface CsatView {
  readonly id: string;
  readonly score: number;
  readonly comment?: string | null;
  readonly channel: string;
  readonly submittedAt: string;
}

export interface PortalCaseSummary {
  readonly id: string;
  readonly number: string;
  readonly customerPartyId: string;
  readonly siteId?: string | null;
  readonly subject: string;
  readonly status: SupportCaseStatus;
  readonly createdAt: string;
  readonly updatedAt: string;
}

export interface PortalMessageView {
  readonly id: string;
  readonly text: string;
  readonly authorType: string;
  readonly createdAt: string;
}

export interface PortalAttachmentView {
  readonly fileId: string;
  readonly originalName: string;
  readonly contentType: string;
  readonly sizeBytes: number;
  readonly classification: string;
  readonly createdAt: string;
  readonly downloadUrl?: string | null;
  readonly downloadExpiresAt?: string | null;
}

export interface PortalCaseDetails {
  readonly case: PortalCaseSummary;
  readonly messages: readonly PortalMessageView[];
  readonly attachments: readonly PortalAttachmentView[];
}

export interface PortalCsatView {
  readonly id: string;
  readonly score: number;
  readonly comment?: string | null;
  readonly submittedAt: string;
}

export interface PortalCaseExport {
  readonly case: PortalCaseDetails;
  readonly exportedAt: string;
  readonly redacted: boolean;
  readonly legalHold: boolean;
}

export interface SupportReportMetricView {
  readonly code: string;
  readonly definition: string;
  readonly value: number;
  readonly unit: string;
  readonly count?: number | null;
}

export interface SupportReportDimensionView {
  readonly dimension: string;
  readonly key: string;
  readonly count: number;
}

export interface SupportReportSummaryView {
  readonly from: string;
  readonly to: string;
  readonly scope: string;
  readonly metrics: readonly SupportReportMetricView[];
  readonly dimensions: readonly SupportReportDimensionView[];
}

export interface SupportReportCaseView {
  readonly id: string;
  readonly number: string;
  readonly subject: string;
  readonly status: SupportCaseStatus;
  readonly channel: SupportChannel;
  readonly customerPartyId?: string | null;
  readonly assignedAgentId?: string | null;
  readonly createdAt: string;
  readonly resolvedAt?: string | null;
  readonly metricCode: string;
  readonly slaStatus: string;
}

export interface SupportReportDrillThroughView {
  readonly metricCode: string;
  readonly page: number;
  readonly pageSize: number;
  readonly total: number;
  readonly items: readonly SupportReportCaseView[];
}

export interface SupportLegacyImportRowView {
  readonly rowReference: string;
  readonly externalCaseId: string;
  readonly status: string;
  readonly issues: readonly string[];
  readonly importedCaseId?: string | null;
  readonly importedMessageCount: number;
  readonly unknownRequester: boolean;
  readonly historicalSlaStatus: string;
}

export interface SupportLegacyImportBatchView {
  readonly batchId: string;
  readonly sourceSystem: string;
  readonly batchReference: string;
  readonly status: string;
  readonly sourceCaseCount: number;
  readonly importedCaseCount: number;
  readonly alreadyImportedCount: number;
  readonly errorCount: number;
  readonly messageCount: number;
  readonly unknownRequesterCount: number;
  readonly historicalSlaUnknownCount: number;
  readonly operation: string;
  readonly rows: readonly SupportLegacyImportRowView[];
}

export interface SupportLegacyImportReconciliationView {
  readonly batchId: string;
  readonly sourceSystem: string;
  readonly batchReference: string;
  readonly sourceCases: number;
  readonly imported: number;
  readonly skipped: number;
  readonly errors: number;
  readonly messages: number;
  readonly attachments: number;
  readonly openCaseCount: number;
  readonly unknownRequesterCount: number;
  readonly historicalSlaUnknownCount: number;
  readonly historicalSlaBasis: string;
}

export interface AiResultMetadata {
  readonly operationId: string;
  readonly auditId: string;
  readonly tool: string;
  readonly status: string;
  readonly provider: string;
  readonly contractVersion: string;
  readonly fallbackUsed: boolean;
  readonly grounded: boolean;
  readonly humanReviewRequired: boolean;
  readonly transactionalActionsAllowed: boolean;
  readonly sources: readonly { readonly sourceId: string; readonly kind: string; readonly title: string }[];
  readonly warnings: readonly string[];
  readonly completedAt: string;
  readonly correlationKey?: string | null;
}

export interface AiToolResult<T> {
  readonly value: T | null;
  readonly metadata: AiResultMetadata;
}

export interface PartyContextInfo {
  readonly displayName: string;
  readonly email?: string | null;
  readonly phone?: string | null;
}

export interface PortalScopeContextView {
  readonly id: string;
  readonly partyId: string;
  readonly partyName: string;
  readonly role: string;
  readonly siteId?: string | null;
}

export interface PortalSessionContextView {
  readonly externalIdentityId: string;
  readonly displayName: string;
  readonly defaultLegalEntityId: string;
  readonly scopes: readonly PortalScopeContextView[];
}

export interface LookupSalesOrderSummary {
  readonly id: string;
  readonly number: string;
  readonly partyId: string;
  readonly customerName?: string | null;
  readonly orderDate: string;
  readonly currencyCode: string;
  readonly totalAmount?: string | number | null;
  readonly commercialState: string;
  readonly fulfillmentState: string;
}

export interface LookupSalesOrderLine {
  readonly id: string;
  readonly sequence: number;
  readonly productVariantId?: string | null;
  readonly unitOfMeasureId?: string | null;
  readonly description: string;
  readonly orderedQuantity: number;
  readonly fulfilledQuantity: number;
  readonly cancelledQuantity: number;
  readonly invoicedQuantity: number;
  readonly remainingQuantity: number;
  readonly unitPrice: number;
}

export interface LookupSalesOrderDetail {
  readonly id: string;
  readonly legalEntityId: string;
  readonly branchId?: string | null;
  readonly number: string;
  readonly partyId: string;
  readonly orderDate: string;
  readonly currencyCode: string;
  readonly warehouseId?: string | null;
  readonly commercialState: string;
  readonly fulfillmentState: string;
  readonly lines: readonly LookupSalesOrderLine[];
}

export interface LookupPaymentSummary {
  readonly id: string;
  readonly number?: string | null;
  readonly reference?: string | null;
  readonly partyId?: string | null;
  readonly customerPartyId?: string | null;
  readonly paymentAccountId: string;
  readonly paymentAccountName?: string | null;
  readonly direction: string;
  readonly amount: number | string;
  readonly currencyCode: string;
  readonly paymentDate?: string | null;
  readonly valueDate?: string | null;
  readonly businessState?: string | null;
}

export interface LookupInvoiceSummary {
  readonly id: string;
  readonly number?: string | null;
  readonly invoiceNumber?: string | null;
  readonly partyId?: string | null;
  readonly invoiceDate?: string | null;
  readonly issueDate?: string | null;
  readonly currencyCode?: string | null;
  readonly totalAmount?: number | string | null;
  readonly status?: string | null;
}

export interface LookupProductSummary {
  readonly id: string;
  readonly name: string;
  readonly sku?: string | null;
  readonly code?: string | null;
}

export interface LookupServiceRequestSummary {
  readonly id: string;
  readonly requestNumber: string;
  readonly title: string;
  readonly state: string;
  readonly customerPartyId?: string | null;
  readonly requestedAt: string;
}

export interface LookupInstalledBaseSummary {
  readonly id: string;
  readonly serialNumber?: string | null;
  readonly productName?: string | null;
  readonly customerPartyId?: string | null;
  readonly status?: string | null;
}

export interface LookupSalesOrderReturnLineEligibility {
  readonly lineId: string;
  readonly sequence: number;
  readonly productVariantId?: string | null;
  readonly unitOfMeasureId?: string | null;
  readonly description: string;
  readonly orderedQuantity: number;
  readonly deliveredQuantity: number;
  readonly alreadyReturnedOrRequestedQuantity: number;
  readonly remainingReturnableQuantity: number;
  readonly eligible: boolean;
}

export interface LookupSalesOrderReturnEligibility {
  readonly orderId: string;
  readonly legalEntityId: string;
  readonly branchId?: string | null;
  readonly partyId: string;
  readonly warehouseId?: string | null;
  readonly number: string;
  readonly commercialState: string;
  readonly fulfillmentState: string;
  readonly lines: readonly LookupSalesOrderReturnLineEligibility[];
}

export interface LookupPaymentRefundEligibility {
  readonly paymentId: string;
  readonly number: string;
  readonly legalEntityId: string;
  readonly partyId?: string | null;
  readonly paymentAccountId: string;
  readonly currencyCode: string;
  readonly originalAmount: number;
  readonly alreadyRequestedOrRefundedAmount: number;
  readonly remainingRefundableAmount: number;
  readonly eligible: boolean;
  readonly paymentDate: string;
  readonly businessState: string;
}

export interface LookupQualityIssueSummary {
  readonly id: string;
  readonly title: string;
  readonly severity: string;
  readonly state?: string | null;
  readonly customerPartyId?: string | null;
}
