using Modules.Support.Entities;

namespace Modules.Support.DTOs;

public sealed record CreateSupportCaseRequest(Guid LegalEntityId, Guid? CustomerPartyId, Guid? RequesterContactId, string Subject, string Description, SupportChannel Channel, SupportPriority Priority = SupportPriority.Normal, SupportSeverity Severity = SupportSeverity.Normal);
public sealed record AddSupportMessageRequest(string Text);
public sealed record ChangeSupportStatusRequest(SupportCaseStatus Status, string? Reason, string? WaitingOn = null, string? ResolutionCode = null, string? ResolutionNotes = null, string? PublicResolution = null);
public sealed record AssignSupportCaseRequest(Guid? AgentId, string? Reason);
public sealed record SupportCaseSummary(Guid Id, string Number, Guid? CustomerPartyId, string Subject, SupportCaseStatus Status, SupportPriority Priority, SupportSeverity Severity, SupportChannel Channel, Guid? AssignedAgentId, DateTimeOffset CreatedAt, DateTimeOffset UpdatedAt);
public sealed record SupportMessageView(Guid Id, SupportMessageVisibility Visibility, string AuthorType, Guid? AuthorId, string Text, DateTimeOffset CreatedAt);
public sealed record SupportCaseDetails(SupportCaseSummary Case, IReadOnlyCollection<SupportMessageView> Messages);
public sealed record AddCaseReferenceRequest(string SourceModule, string SourceType, Guid SourceId, string? ReferenceLabel);
public sealed record CaseReferenceView(Guid Id, string SourceModule, string SourceType, Guid SourceId, string? ReferenceLabel, DateTimeOffset CreatedAt);
public sealed record AddPhoneInteractionRequest(string Direction, string PhoneNumber, DateTimeOffset StartedAt, int? DurationSeconds, string? Outcome, string? RecordingReference, string? Notes);
public sealed record PhoneInteractionView(Guid Id, string Direction, string PhoneNumber, DateTimeOffset StartedAt, int? DurationSeconds, string? Outcome, string? Notes, DateTimeOffset CreatedAt);
public sealed record CreateSupportHandoffRequest(string TargetCapability, string RequestType, string? ContextJson, string IdempotencyKey);
public sealed record HandoffView(Guid Id, string TargetCapability, string RequestType, string State, string? LinkedObjectType, Guid? LinkedObjectId, DateTimeOffset CreatedAt);
public sealed record SubmitCsatRequest(int Score, string? Comment, string Channel);
public sealed record CsatView(Guid Id, int Score, string? Comment, string Channel, DateTimeOffset SubmittedAt);
public sealed record ResolveExternalIdentityRequest(string Channel, string Address, string? DisplayName, string? ProviderIdentityReference);
public sealed record ExternalIdentityView(Guid Id, string Channel, string NormalizedAddress, string? DisplayName, string VerificationState, Guid? LinkedContactId, Guid? LinkedPartyId, DateTimeOffset CreatedAt);
public sealed record LinkExternalIdentityRequest(Guid? ContactId, Guid? PartyId, string Reason);
public sealed record KnowledgeArticleView(Guid Id, string Slug, string Title, string Locale, Guid? CategoryId, double Rank);
public sealed record MergeSupportCaseRequest(Guid TargetCaseId, string Reason);
public sealed record SplitSupportCaseRequest(string Subject, string Description, SupportChannel Channel, string Reason);
public sealed record SupportCaseRelationView(Guid Id, Guid SourceCaseId, Guid TargetCaseId, string RelationType, string Reason, DateTimeOffset CreatedAt);
public sealed record SupportCaseSlaView(Guid Id, Guid CaseId, Guid PolicyVersionId, DateTimeOffset? FirstResponseDueAt, DateTimeOffset? NextResponseDueAt, DateTimeOffset ResolutionDueAt, DateTimeOffset? FirstResponseAt, DateTimeOffset? ResolutionAt, bool FirstResponseBreached, bool ResolutionBreached, long PausedSeconds);
public sealed record SupportSlaRiskView(Guid CaseId, Guid SlaId, DateTimeOffset? FirstResponseDueAt, DateTimeOffset ResolutionDueAt, bool FirstResponseBreached, bool ResolutionBreached);
