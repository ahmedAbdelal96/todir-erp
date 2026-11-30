using Modules.Support.Entities;

namespace Modules.Support.DTOs;

public sealed record CreateSupportCaseRequest(Guid LegalEntityId, Guid? CustomerPartyId, Guid? RequesterContactId, string Subject, string Description, SupportChannel Channel, SupportPriority Priority = SupportPriority.Normal, SupportSeverity Severity = SupportSeverity.Normal);
public sealed record AddSupportMessageRequest(string Text);
public sealed record ChangeSupportStatusRequest(SupportCaseStatus Status, string? Reason);
public sealed record AssignSupportCaseRequest(Guid? AgentId, string? Reason);
public sealed record SupportCaseSummary(Guid Id, string Number, Guid? CustomerPartyId, string Subject, SupportCaseStatus Status, SupportPriority Priority, SupportSeverity Severity, SupportChannel Channel, Guid? AssignedAgentId, DateTimeOffset CreatedAt, DateTimeOffset UpdatedAt);
public sealed record SupportMessageView(Guid Id, SupportMessageVisibility Visibility, string AuthorType, Guid? AuthorId, string Text, DateTimeOffset CreatedAt);
public sealed record SupportCaseDetails(SupportCaseSummary Case, IReadOnlyCollection<SupportMessageView> Messages);
