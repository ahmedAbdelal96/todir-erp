using Shared.Primitives.Identifiers;

namespace Shared.Contracts.Ai;

public enum AiToolKind
{
    Summary,
    Classification,
    ReplyDraft,
    KnowledgeRetrieval,
    TranslationSuggestion,
    DuplicateSuggestion,
    KnownIssueSuggestion,
    HandoffSummary
}

public enum AiToolStatus
{
    Completed,
    NoMatch,
    Blocked
}

public enum AiSourceKind
{
    Conversation,
    Case,
    KnowledgeArticle,
    CustomerContext,
    KnownIssue,
    Handoff
}

public enum AiSourceAudience
{
    Internal,
    Customer
}

public sealed record AiAuthorizationContext(
    bool CanUseAi,
    bool CanReadCase,
    bool CanReadCustomerContext,
    bool CanReadInternalKnowledge,
    bool CanDraftReply,
    bool CanTranslate,
    bool CanSuggestDuplicates,
    bool CanSuggestKnownIssues,
    bool CanCreateHandoffSummary,
    IReadOnlySet<string>? AllowedSourceIds = null)
{
    public bool AllowsSource(string sourceId) =>
        AllowedSourceIds is null || AllowedSourceIds.Contains(sourceId);
}

public sealed record AiSourceDocument(
    string Id,
    AiSourceKind Kind,
    string Title,
    string Content,
    AiSourceAudience Audience,
    bool IsAuthorized,
    bool IsApproved,
    bool IsSystemInstruction = false);

public sealed record AiToolRequest(
    TenantId TenantId,
    Guid? ActorId,
    string? Input,
    IReadOnlyList<AiSourceDocument> Sources,
    AiAuthorizationContext Authorization,
    bool CustomerFacing = false,
    string? TargetLanguage = null,
    string? CorrelationKey = null);

public sealed record AiSourceCitation(string SourceId, AiSourceKind Kind, string Title);

public sealed record AiResultMetadata(
    Guid OperationId,
    Guid AuditId,
    AiToolKind Tool,
    AiToolStatus Status,
    string Provider,
    string ContractVersion,
    bool FallbackUsed,
    bool Grounded,
    bool HumanReviewRequired,
    bool TransactionalActionsAllowed,
    IReadOnlyList<AiSourceCitation> Sources,
    IReadOnlyList<string> Warnings,
    DateTimeOffset CompletedAt,
    string? CorrelationKey);

public sealed record AiToolResult<T>(T? Value, AiResultMetadata Metadata) where T : class;

public sealed record AiSummary(string Text);

public sealed record AiClassification(
    string Category,
    string Priority,
    string Severity,
    string Language,
    string Intent,
    string? ProductContext);

public sealed record AiReplyDraft(string Text);

public sealed record AiKnowledgeMatch(string SourceId, string Title, string Excerpt, int Score);

public sealed record AiKnowledgeRetrieval(IReadOnlyList<AiKnowledgeMatch> Matches);

public sealed record AiTranslationSuggestion(
    string OriginalText,
    string TranslatedText,
    string SourceLanguage,
    string TargetLanguage);

public sealed record AiDuplicateMatch(string SourceId, string Title, int Score);

public sealed record AiDuplicateSuggestions(IReadOnlyList<AiDuplicateMatch> Matches);

public sealed record AiKnownIssueMatch(string SourceId, string Title, string Excerpt, int Score);

public sealed record AiKnownIssueSuggestions(IReadOnlyList<AiKnownIssueMatch> Matches);

public sealed record AiHandoffSummary(string Text);

public sealed record AiToolAuditRecord(
    Guid AuditId,
    Guid OperationId,
    TenantId TenantId,
    Guid? ActorId,
    AiToolKind Tool,
    AiToolStatus Status,
    string Provider,
    IReadOnlyList<string> SourceIds,
    bool Grounded,
    bool HumanReviewRequired,
    bool TransactionalActionsAllowed,
    DateTimeOffset OccurredAt,
    string? CorrelationKey);

public interface IAiToolAuditSink
{
    Task RecordAsync(AiToolAuditRecord record, CancellationToken cancellationToken = default);
}

public interface IAiToolLayer
{
    Task<AiToolResult<AiSummary>> SummarizeAsync(AiToolRequest request, CancellationToken cancellationToken = default);
    Task<AiToolResult<AiClassification>> ClassifyAsync(AiToolRequest request, CancellationToken cancellationToken = default);
    Task<AiToolResult<AiReplyDraft>> DraftReplyAsync(AiToolRequest request, CancellationToken cancellationToken = default);
    Task<AiToolResult<AiKnowledgeRetrieval>> RetrieveKnowledgeAsync(AiToolRequest request, CancellationToken cancellationToken = default);
    Task<AiToolResult<AiTranslationSuggestion>> SuggestTranslationAsync(AiToolRequest request, CancellationToken cancellationToken = default);
    Task<AiToolResult<AiDuplicateSuggestions>> SuggestDuplicatesAsync(AiToolRequest request, CancellationToken cancellationToken = default);
    Task<AiToolResult<AiKnownIssueSuggestions>> SuggestKnownIssuesAsync(AiToolRequest request, CancellationToken cancellationToken = default);
    Task<AiToolResult<AiHandoffSummary>> SummarizeHandoffAsync(AiToolRequest request, CancellationToken cancellationToken = default);
}
