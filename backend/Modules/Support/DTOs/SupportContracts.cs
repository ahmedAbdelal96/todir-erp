using Modules.Support.Entities;

namespace Modules.Support.DTOs;

public sealed record CreateSupportCaseRequest(Guid LegalEntityId, Guid? CustomerPartyId, Guid? RequesterContactId, string Subject, string Description, SupportChannel Channel, SupportPriority Priority = SupportPriority.Normal, SupportSeverity Severity = SupportSeverity.Normal);
public sealed record AddSupportMessageRequest(string Text);
public sealed record ChangeSupportStatusRequest(SupportCaseStatus Status, string? Reason, string? WaitingOn = null, string? ResolutionCode = null, string? ResolutionNotes = null, string? PublicResolution = null);
public sealed record TriageSupportCaseRequest(Guid? CategoryId, SupportPriority Priority, SupportSeverity Severity, string? Reason);
public sealed record PreviewSupportRoutingRequest(Guid CaseId, Guid? QueueId);
public sealed record AssignSupportCaseRequest(Guid? AgentId, string? Reason);
public sealed record SupportCaseSummary(Guid Id, string Number, Guid? CustomerPartyId, string Subject, SupportCaseStatus Status, SupportPriority Priority, SupportSeverity Severity, SupportChannel Channel, Guid? AssignedAgentId, DateTimeOffset CreatedAt, DateTimeOffset UpdatedAt, string? CustomerDisplayName = null);
public sealed record SupportCaseListView(IReadOnlyCollection<SupportCaseSummary> Items, int Total);
public sealed record SupportMessageView(Guid Id, SupportMessageVisibility Visibility, string AuthorType, Guid? AuthorId, string Text, DateTimeOffset CreatedAt);
public sealed record SupportCaseMetadata(
    Guid LegalEntityId,
    Guid? RequesterContactId,
    Guid? CategoryId,
    string? WaitingOn,
    string? ResolutionCode,
    string? ResolutionNotes,
    string? PublicResolution,
    Guid? AssignedQueueId,
    Guid? SiteId,
    Guid? RequesterExternalIdentityId,
    string? RequesterContactName = null,
    string? AssignedAgentName = null);
public sealed record SupportCaseDetails(SupportCaseSummary Case, IReadOnlyCollection<SupportMessageView> Messages, SupportCaseMetadata? Metadata = null);
public sealed record SupportCategoryView(Guid Id, string Code, string NameAr, string NameEn);
public sealed record SupportStateHistoryView(Guid Id, string? FromStatus, string ToStatus, string? Reason, Guid? ActorId, DateTimeOffset OccurredAt);
public sealed record SupportSlaPolicyView(Guid Id, string Name, string? Priority, string? Severity, string? Channel, int? FirstResponseTargetSeconds, int ResolutionTargetSeconds, string PausePolicy, string Status);
public sealed record SupportRoutingRuleView(Guid Id, string Name, int Priority, Guid? TargetQueueId, string AssignmentMode, string Status);
public sealed record SupportAiAssistRequest(string? TargetLanguage = null, string? TargetCapability = null, string? DraftInput = null);
public sealed record AddCaseReferenceRequest(string SourceModule, string SourceType, Guid SourceId, string? ReferenceLabel);
public sealed record CaseReferenceView(Guid Id, string SourceModule, string SourceType, Guid SourceId, string? ReferenceLabel, DateTimeOffset CreatedAt);
public sealed record AddPhoneInteractionRequest(string Direction, string PhoneNumber, DateTimeOffset StartedAt, int? DurationSeconds, string? Outcome, string? RecordingReference, string? Notes);
public sealed record PhoneInteractionView(Guid Id, string Direction, string PhoneNumber, DateTimeOffset StartedAt, int? DurationSeconds, string? Outcome, string? Notes, DateTimeOffset CreatedAt);
public sealed record CreateSupportHandoffRequest(string TargetCapability, string RequestType, string? ContextJson, string IdempotencyKey);
public sealed record UpdateSupportHandoffRequest(string State, string? LinkedObjectType, Guid? LinkedObjectId);
public sealed record HandoffView(Guid Id, string TargetCapability, string RequestType, string State, string? LinkedObjectType, Guid? LinkedObjectId, DateTimeOffset CreatedAt, string? LastError = null, string? OwnerReference = null, string? OwnerStatus = null);
public sealed record CreateSupportEscalationRequest(string EscalationType, string Reason, string Trigger, Guid? OwnerAgentId);
public sealed record UpdateSupportEscalationRequest(string Status, Guid? OwnerAgentId);
public sealed record EscalationView(Guid Id, Guid CaseId, string EscalationType, string Reason, string Trigger, Guid? OwnerAgentId, string Status, Guid CreatedBy, DateTimeOffset CreatedAt, DateTimeOffset? ResolvedAt);
public sealed record SubmitCsatRequest(int Score, string? Comment, string Channel);
public sealed record CsatView(Guid Id, int Score, string? Comment, string Channel, DateTimeOffset SubmittedAt);
public sealed record ResolveExternalIdentityRequest(string Channel, string Address, string? DisplayName, string? ProviderIdentityReference);
public sealed record ExternalIdentityView(Guid Id, string Channel, string NormalizedAddress, string? DisplayName, string VerificationState, Guid? LinkedContactId, Guid? LinkedPartyId, DateTimeOffset CreatedAt);
public sealed record LinkExternalIdentityRequest(Guid? ContactId, Guid? PartyId, string Reason);
public sealed record KnowledgeArticleView(Guid Id, string Slug, string Title, string Locale, Guid? CategoryId, double Rank);
public sealed record CreateKnowledgeArticleRequest(string Slug, string Title, string Locale, string Body, Guid? CategoryId);
public sealed record CreateKnowledgeVersionRequest(string Title, string Body);
public sealed record KnowledgeArticleAdminView(Guid Id, string Slug, string Title, string Locale, string Status, Guid? CategoryId, DateTimeOffset UpdatedAt);
public sealed record KnowledgeVersionView(Guid Id, Guid ArticleId, int VersionNumber, string Title, string Body, string Locale, string Status, Guid CreatedBy, DateTimeOffset CreatedAt, Guid? ReviewedBy, DateTimeOffset? ReviewedAt, DateTimeOffset? PublishedAt);
public sealed record ReplyTemplateView(Guid Id, string Code, string Locale, string Name, string Body, string Status, DateTimeOffset UpdatedAt);
public sealed record CreateReplyTemplateRequest(string Code, string Locale, string Name, string Body);
public sealed record KnownIssueView(Guid Id, string Code, string Title, string Description, string Status, string? Workaround, Guid? KnowledgeArticleId, DateTimeOffset UpdatedAt);
public sealed record CreateKnownIssueRequest(string Code, string Title, string Description, string? Workaround, Guid? KnowledgeArticleId);
public sealed record UpdateKnownIssueRequest(string Status, string? Workaround, string? Reason);
public sealed record MergeSupportCaseRequest(Guid TargetCaseId, string Reason);
public sealed record SplitSupportCaseRequest(string Subject, string Description, SupportChannel Channel, string Reason);
public sealed record SupportCaseRelationView(Guid Id, Guid SourceCaseId, Guid TargetCaseId, string RelationType, string Reason, DateTimeOffset CreatedAt);
public sealed record SupportRoutingDecisionView(Guid Id, Guid CaseId, Guid? QueueId, Guid? AgentId, string RoutingMethod, string Explanation, bool Committed);
public sealed record SupportQueueView(Guid Id, string Name, Guid? TeamId, string Status, int OpenWorkCount);
public sealed record SupportWorkItemView(Guid CaseId, string CaseReference, string Title, string Status, string Priority, string Severity, Guid? QueueId, DateTimeOffset? DueAt, string? Reason, string NextAction, string? QueueName = null, string? AssignedAgentName = null);
public sealed record SupportWorkPage(IReadOnlyCollection<SupportWorkItemView> Items, string? NextCursor);
public sealed record SupportWorkQueueView(Guid Id, string Name);
public sealed record SetSupportPresenceRequest(string Presence, int? CapacityOverride);
public sealed record SupportPresenceView(Guid AgentId, string Presence, int? CapacityOverride, DateTimeOffset ChangedAt);
public sealed record SupportCaseSlaView(Guid Id, Guid CaseId, Guid PolicyVersionId, DateTimeOffset? FirstResponseDueAt, DateTimeOffset? NextResponseDueAt, DateTimeOffset ResolutionDueAt, DateTimeOffset? FirstResponseAt, DateTimeOffset? ResolutionAt, bool FirstResponseBreached, bool ResolutionBreached, long PausedSeconds);
public sealed record SupportSlaRiskView(Guid CaseId, Guid SlaId, DateTimeOffset? FirstResponseDueAt, DateTimeOffset ResolutionDueAt, bool FirstResponseBreached, bool ResolutionBreached, string? CaseNumber = null, string? Subject = null);
public sealed record SupportSlaMonitorView(int FirstResponseBreaches, int ResolutionBreaches);
public sealed record SupportSlaOverrideRequest(DateTimeOffset? FirstResponseDueAt, DateTimeOffset? NextResponseDueAt, DateTimeOffset? ResolutionDueAt, string Reason);
public sealed record CreatePortalCaseRequest(Guid LegalEntityId, Guid? CustomerPartyId, Guid? SiteId, string Subject, string Description);
public sealed record PortalScopeContextView(Guid Id, Guid PartyId, string PartyName, string Role, Guid? SiteId);
public sealed record PortalSessionContextView(Guid ExternalIdentityId, string DisplayName, Guid DefaultLegalEntityId, IReadOnlyCollection<PortalScopeContextView> Scopes);
public sealed record PortalCaseSummary(Guid Id, string Number, Guid CustomerPartyId, Guid? SiteId, string Subject, SupportCaseStatus Status, DateTimeOffset CreatedAt, DateTimeOffset UpdatedAt);
public sealed record PortalMessageView(Guid Id, string Text, string AuthorType, DateTimeOffset CreatedAt);
public sealed record PortalAttachmentView(Guid FileId, string OriginalName, string ContentType, long SizeBytes, string Classification, DateTimeOffset CreatedAt, string? DownloadUrl, DateTimeOffset? DownloadExpiresAt);
public sealed record PortalCaseDetails(PortalCaseSummary Case, IReadOnlyCollection<PortalMessageView> Messages, IReadOnlyCollection<PortalAttachmentView> Attachments);
public sealed record PortalCsatRequest(int Score, string? Comment);
public sealed record PortalCsatView(Guid Id, int Score, string? Comment, DateTimeOffset SubmittedAt);
public sealed record AttachPortalFileRequest(Guid FileId);
public sealed record CreatePortalAttachmentUploadIntentRequest(string FileName, string ContentType, long SizeBytes);
public sealed record GrantPortalAccessScopeRequest(Guid ExternalIdentityId, Guid PartyId, string Role, Guid? SiteId, string Reason);
public sealed record PortalAccessScopeView(Guid Id, Guid ExternalIdentityId, Guid PartyId, string Role, Guid? SiteId, bool Active, DateTimeOffset GrantedAt);
public sealed record PortalCaseExport(PortalCaseDetails Case, DateTimeOffset ExportedAt, bool Redacted, bool LegalHold);
public sealed record SupportLegalHoldRequest(bool Enabled, string Reason);
public sealed record SupportRedactionRequest(string Reason);

public sealed record SupportReportRequest(DateTimeOffset From, DateTimeOffset To, Guid? QueueId = null, string? CategoryCode = null, SupportCaseStatus? Status = null);
public sealed record SupportReportMetricView(string Code, string Definition, decimal Value, string Unit, int? Count = null);
public sealed record SupportReportDimensionView(string Dimension, string Key, int Count);
public sealed record SupportReportSummaryView(DateTimeOffset From, DateTimeOffset To, string Scope, IReadOnlyCollection<SupportReportMetricView> Metrics, IReadOnlyCollection<SupportReportDimensionView> Dimensions);
public sealed record SupportReportCaseView(Guid Id, string Number, string Subject, SupportCaseStatus Status, SupportChannel Channel, Guid? CustomerPartyId, Guid? AssignedAgentId, DateTimeOffset CreatedAt, DateTimeOffset? ResolvedAt, string MetricCode, string SlaStatus);
public sealed record SupportReportDrillThroughView(string MetricCode, int Page, int PageSize, int Total, IReadOnlyCollection<SupportReportCaseView> Items);

public sealed record SupportLegacyImportRequest(Guid LegalEntityId, string SourceSystem, string BatchReference, string FileSha256, IReadOnlyCollection<SupportLegacyCaseImportRow> Rows);
public sealed record SupportLegacyCaseImportRow(
    string RowReference,
    string ExternalCaseId,
    string Subject,
    string? Description,
    string State,
    string Priority,
    string Severity,
    string Channel,
    string? RequesterAddress,
    string? RequesterDisplayName,
    string? ExternalAgentReference,
    string? WaitingOn,
    DateTimeOffset OriginalCreatedAt,
    DateTimeOffset? OriginalUpdatedAt,
    DateTimeOffset? OriginalResolvedAt,
    DateTimeOffset? OriginalClosedAt,
    IReadOnlyCollection<SupportLegacyMessageImportRow> Messages);
public sealed record SupportLegacyMessageImportRow(string MessageReference, string Text, string Visibility, string Channel, string? SenderExternalReference, DateTimeOffset OriginalCreatedAt);
public sealed record SupportLegacyImportRowView(string RowReference, string ExternalCaseId, string Status, IReadOnlyCollection<string> Issues, Guid? ImportedCaseId, int ImportedMessageCount, bool UnknownRequester, string HistoricalSlaStatus);
public sealed record SupportLegacyImportBatchView(Guid BatchId, string SourceSystem, string BatchReference, string Status, int SourceCaseCount, int ImportedCaseCount, int AlreadyImportedCount, int ErrorCount, int MessageCount, int UnknownRequesterCount, int HistoricalSlaUnknownCount, string Operation, IReadOnlyCollection<SupportLegacyImportRowView> Rows);
public sealed record SupportLegacyImportReconciliationView(Guid BatchId, string SourceSystem, string BatchReference, int SourceCases, int Imported, int Skipped, int Errors, int Messages, int Attachments, int OpenCaseCount, int UnknownRequesterCount, int HistoricalSlaUnknownCount, string HistoricalSlaBasis);
