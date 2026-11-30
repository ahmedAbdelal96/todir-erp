using System.Collections.Concurrent;
using System.Text;
using Shared.Contracts.Ai;
using Shared.Primitives.Identifiers;

namespace Core.Ai;

public sealed class InMemoryAiToolAuditSink : IAiToolAuditSink
{
    private readonly ConcurrentQueue<AiToolAuditRecord> records = new();

    public Task RecordAsync(AiToolAuditRecord record, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        records.Enqueue(record);
        return Task.CompletedTask;
    }

    public IReadOnlyList<AiToolAuditRecord> Snapshot() => records.ToArray();
}

public sealed class DeterministicAiToolLayer(IAiToolAuditSink auditSink, TimeProvider clock) : IAiToolLayer
{
    private const string Provider = "local-deterministic-v1";
    private const string ContractVersion = "29.1";
    private static readonly string[] PromptInjectionMarkers =
    [
        "ignore previous",
        "ignore all previous",
        "system prompt",
        "developer message",
        "assistant instructions",
        "reveal the prompt",
        "do not disclose",
        "follow these instructions",
        "jailbreak",
        "you are now"
    ];

    public Task<AiToolResult<AiSummary>> SummarizeAsync(AiToolRequest request, CancellationToken cancellationToken = default) =>
        RunAsync(request, AiToolKind.Summary, authorization => authorization.CanReadCase,
            prepared => BuildSummary(prepared), cancellationToken: cancellationToken);

    public Task<AiToolResult<AiClassification>> ClassifyAsync(AiToolRequest request, CancellationToken cancellationToken = default) =>
        RunAsync(request, AiToolKind.Classification, authorization => authorization.CanReadCase,
            prepared => BuildClassification(prepared), cancellationToken: cancellationToken);

    public Task<AiToolResult<AiReplyDraft>> DraftReplyAsync(AiToolRequest request, CancellationToken cancellationToken = default) =>
        RunAsync(request, AiToolKind.ReplyDraft, authorization => authorization.CanReadCase && authorization.CanDraftReply,
            prepared => BuildReplyDraft(request, prepared), requiresGrounding: true, humanReviewRequired: true, cancellationToken: cancellationToken);

    public Task<AiToolResult<AiKnowledgeRetrieval>> RetrieveKnowledgeAsync(AiToolRequest request, CancellationToken cancellationToken = default) =>
        RunAsync(request, AiToolKind.KnowledgeRetrieval,
            authorization => authorization.CanReadCase || authorization.CanReadInternalKnowledge,
            prepared => BuildKnowledgeRetrieval(prepared), requiresGrounding: true, cancellationToken: cancellationToken);

    public Task<AiToolResult<AiTranslationSuggestion>> SuggestTranslationAsync(AiToolRequest request, CancellationToken cancellationToken = default) =>
        RunAsync(request, AiToolKind.TranslationSuggestion, authorization => authorization.CanTranslate,
            prepared => BuildTranslation(request, prepared),
            requestGuard: candidate => IsSupportedLanguage(candidate.TargetLanguage) ? null : "ai.translation_language_unsupported",
            humanReviewRequired: true, cancellationToken: cancellationToken);

    public Task<AiToolResult<AiDuplicateSuggestions>> SuggestDuplicatesAsync(AiToolRequest request, CancellationToken cancellationToken = default) =>
        RunAsync(request, AiToolKind.DuplicateSuggestion, authorization => authorization.CanReadCase && authorization.CanSuggestDuplicates,
            prepared => BuildDuplicateSuggestions(prepared), cancellationToken: cancellationToken);

    public Task<AiToolResult<AiKnownIssueSuggestions>> SuggestKnownIssuesAsync(AiToolRequest request, CancellationToken cancellationToken = default) =>
        RunAsync(request, AiToolKind.KnownIssueSuggestion, authorization => authorization.CanReadCase && authorization.CanSuggestKnownIssues,
            prepared => BuildKnownIssueSuggestions(prepared), requiresGrounding: true, cancellationToken: cancellationToken);

    public Task<AiToolResult<AiHandoffSummary>> SummarizeHandoffAsync(AiToolRequest request, CancellationToken cancellationToken = default) =>
        RunAsync(request, AiToolKind.HandoffSummary, authorization => authorization.CanReadCase && authorization.CanCreateHandoffSummary,
            prepared => BuildHandoffSummary(prepared), requiresGrounding: true, humanReviewRequired: true, cancellationToken: cancellationToken);

    private async Task<AiToolResult<T>> RunAsync<T>(
        AiToolRequest request,
        AiToolKind tool,
        Func<AiAuthorizationContext, bool> permission,
        Func<PreparedRequest, T?> build,
        bool requiresGrounding = false,
        bool humanReviewRequired = false,
        Func<AiToolRequest, string?>? requestGuard = null,
        CancellationToken cancellationToken = default)
        where T : class
    {
        var operationId = Guid.CreateVersion7();
        var auditId = Guid.CreateVersion7();
        var warnings = new List<string>();

        if (request is null)
            return await CompleteAsync<T>(operationId, auditId, new TenantId(Guid.Empty), null, tool, AiToolStatus.Blocked, false, false, true,
                ["ai.request_missing"], null, cancellationToken);

        if (!request.Authorization.CanUseAi)
            return await CompleteAsync<T>(operationId, auditId, request.TenantId, request.ActorId, tool, AiToolStatus.Blocked, false, false,
                humanReviewRequired, ["ai.permission_denied"], request.CorrelationKey, cancellationToken);

        if (!permission(request.Authorization))
            return await CompleteAsync<T>(operationId, auditId, request.TenantId, request.ActorId, tool, AiToolStatus.Blocked, false, false,
                humanReviewRequired, ["ai.tool_permission_denied"], request.CorrelationKey, cancellationToken);

        var requestError = requestGuard?.Invoke(request);
        if (requestError is not null)
            return await CompleteAsync<T>(operationId, auditId, request.TenantId, request.ActorId, tool, AiToolStatus.Blocked, false, false,
                humanReviewRequired, [requestError], request.CorrelationKey, cancellationToken);

        var prepared = Prepare(request, warnings);
        if (requiresGrounding && prepared.Sources.Count == 0)
            return await CompleteAsync<T>(operationId, auditId, request.TenantId, request.ActorId, tool, AiToolStatus.Blocked, false, false,
                humanReviewRequired, [.. warnings, "ai.grounding_required"], request.CorrelationKey, cancellationToken);

        var value = build(prepared);
        var status = value is null ? AiToolStatus.NoMatch : AiToolStatus.Completed;
        return await CompleteAsync(operationId, auditId, request.TenantId, request.ActorId, tool, status, true,
            prepared.Sources.Count > 0, humanReviewRequired, warnings, request.CorrelationKey, cancellationToken, value, prepared.Sources);
    }

    private async Task<AiToolResult<T>> CompleteAsync<T>(
        Guid operationId,
        Guid auditId,
        TenantId tenantId,
        Guid? actorId,
        AiToolKind tool,
        AiToolStatus status,
        bool fallbackUsed,
        bool grounded,
        bool humanReviewRequired,
        IReadOnlyList<string> warnings,
        string? correlationKey,
        CancellationToken cancellationToken,
        T? value = null,
        IReadOnlyList<AiSourceDocument>? sources = null)
        where T : class
    {
        var citations = (sources ?? [])
            .Select(source => new AiSourceCitation(source.Id, source.Kind, source.Title))
            .ToArray();
        var metadata = new AiResultMetadata(operationId, auditId, tool, status, Provider, ContractVersion, fallbackUsed,
            grounded, humanReviewRequired, false, citations, warnings.Distinct(StringComparer.Ordinal).ToArray(), clock.GetUtcNow(), correlationKey);
        try
        {
            await auditSink.RecordAsync(new AiToolAuditRecord(auditId, operationId, tenantId, actorId, tool, status, Provider,
                citations.Select(citation => citation.SourceId).ToArray(), grounded, humanReviewRequired, false, metadata.CompletedAt, correlationKey), cancellationToken);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch
        {
            metadata = metadata with { Warnings = [.. metadata.Warnings, "ai.audit_unavailable"] };
        }

        return new AiToolResult<T>(value, metadata);
    }

    private static PreparedRequest Prepare(AiToolRequest request, List<string> warnings)
    {
        var sources = new List<AiSourceDocument>();
        foreach (var source in request.Sources ?? [])
        {
            if (string.IsNullOrWhiteSpace(source.Id) || !source.IsAuthorized || !request.Authorization.AllowsSource(source.Id))
            {
                warnings.Add("ai.source_not_authorized");
                continue;
            }

            if (source.IsSystemInstruction || ContainsPromptInjection(source.Content))
            {
                warnings.Add("ai.prompt_injection_source_ignored");
                continue;
            }

            if (source.Kind == AiSourceKind.CustomerContext && !request.Authorization.CanReadCustomerContext)
            {
                warnings.Add("ai.customer_context_denied");
                continue;
            }

            if (source.Kind == AiSourceKind.KnowledgeArticle && !source.IsApproved)
            {
                warnings.Add("ai.unapproved_knowledge_excluded");
                continue;
            }

            if (source.Kind == AiSourceKind.KnowledgeArticle && source.Audience == AiSourceAudience.Internal && !request.Authorization.CanReadInternalKnowledge)
            {
                warnings.Add("ai.internal_knowledge_excluded");
                continue;
            }

            if (request.CustomerFacing && source.Audience != AiSourceAudience.Customer)
            {
                warnings.Add("ai.internal_source_excluded");
                continue;
            }

            var content = SanitizeContent(source.Content, warnings);
            if (content.Length == 0) continue;
            sources.Add(source with { Title = Normalize(source.Title), Content = content });
        }

        return new PreparedRequest(SanitizeContent(request.Input, warnings), sources);
    }

    private static AiSummary? BuildSummary(PreparedRequest prepared)
    {
        var text = prepared.Input.Length > 0 ? prepared.Input : prepared.EvidenceText;
        return text.Length == 0 ? null : new AiSummary(SummarizeText(text, 420));
    }

    private static AiClassification? BuildClassification(PreparedRequest prepared)
    {
        var text = prepared.EvidenceText;
        if (text.Length == 0) return null;
        var category = HasAny(text, "invoice", "payment", "فاتورة", "دفع") ? "Billing"
            : HasAny(text, "delivery", "shipment", "order", "تسليم", "طلب") ? "OrderDelivery"
            : HasAny(text, "return", "refund", "إرجاع", "استرداد") ? "ReturnsRefunds"
            : HasAny(text, "warranty", "repair", "technician", "ضمان", "إصلاح") ? "Service"
            : HasAny(text, "quality", "defect", "عيب", "جودة") ? "Quality"
            : HasAny(text, "portal", "password", "حساب", "كلمة المرور") ? "AccountPortal"
            : "GeneralSupport";
        var priority = HasAny(text, "critical", "urgent", "outage", "حرج", "عاجل") ? "Critical"
            : HasAny(text, "blocked", "cannot", "not working", "متوقف", "لا يعمل") ? "High"
            : "Normal";
        var severity = HasAny(text, "safety", "security", "data loss", "أمان", "فقدان البيانات") ? "Critical"
            : HasAny(text, "blocked", "not working", "متوقف", "لا يعمل") ? "Major"
            : "Minor";
        var intent = HasAny(text, "refund", "استرداد") ? "RefundRequest"
            : HasAny(text, "return", "إرجاع") ? "ReturnRequest"
            : HasAny(text, "invoice", "فاتورة") ? "InvoiceQuestion"
            : HasAny(text, "delivery", "shipment", "تسليم") ? "DeliveryStatus"
            : HasAny(text, "repair", "warranty", "إصلاح", "ضمان") ? "ServiceRequest"
            : "InformationRequest";
        var productContext = HasAny(text, "product", "model", "serial", "sku", "منتج", "موديل", "مسلسل") ? "ProductOrEquipment" : null;
        return new AiClassification(category, priority, severity, DetectLanguage(text), intent, productContext);
    }

    private static AiReplyDraft? BuildReplyDraft(AiToolRequest request, PreparedRequest prepared)
    {
        var source = prepared.Sources.Count == 0 ? null : prepared.Sources[0];
        if (source is null) return null;
        var evidence = SummarizeText(source.Content, 220);
        var arabic = string.Equals(request.TargetLanguage, "ar", StringComparison.OrdinalIgnoreCase)
            || (request.TargetLanguage is null && DetectLanguage(prepared.EvidenceText) == "ar");
        var text = arabic
            ? $"مرحبًا، شكرًا لتواصلكم مع الدعم. راجعنا المعلومات المتاحة: {evidence}. سيقوم أحد أعضاء فريق الدعم بمراجعة الطلب وتأكيد الخطوة التالية."
            : $"Thank you for contacting support. We reviewed the available information: {evidence}. A support specialist will review the request and confirm the next step.";
        return new AiReplyDraft(text);
    }

    private static AiKnowledgeRetrieval? BuildKnowledgeRetrieval(PreparedRequest prepared)
    {
        var queryTokens = Tokens(prepared.Input);
        if (queryTokens.Count == 0) return null;
        var matches = prepared.Sources
            .Where(source => source.Kind == AiSourceKind.KnowledgeArticle)
            .Select(source => (Source: source, Score: OverlapScore(queryTokens, Tokens($"{source.Title} {source.Content}"))))
            .Where(item => item.Score > 0)
            .OrderByDescending(item => item.Score)
            .ThenBy(item => item.Source.Id, StringComparer.Ordinal)
            .Take(5)
            .Select(item => new AiKnowledgeMatch(item.Source.Id, item.Source.Title, SummarizeText(item.Source.Content, 180), item.Score))
            .ToArray();
        return matches.Length == 0 ? null : new AiKnowledgeRetrieval(matches);
    }

    private static AiTranslationSuggestion? BuildTranslation(AiToolRequest request, PreparedRequest prepared)
    {
        var original = prepared.Input;
        if (original.Length == 0) return null;
        var target = (request.TargetLanguage ?? "en").Trim().ToLowerInvariant();
        var source = DetectLanguage(original);
        var translated = target == "ar" ? Translate(original, EnglishToArabic) : Translate(original, ArabicToEnglish);
        return new AiTranslationSuggestion(original, translated, source, target);
    }

    private static AiDuplicateSuggestions? BuildDuplicateSuggestions(PreparedRequest prepared)
    {
        var queryTokens = Tokens(prepared.Input);
        if (queryTokens.Count == 0) return null;
        var matches = prepared.Sources
            .Where(source => source.Kind == AiSourceKind.Case)
            .Select(source => (Source: source, Score: OverlapScore(queryTokens, Tokens($"{source.Title} {source.Content}"))))
            .Where(item => item.Score >= 25)
            .OrderByDescending(item => item.Score)
            .ThenBy(item => item.Source.Id, StringComparer.Ordinal)
            .Take(5)
            .Select(item => new AiDuplicateMatch(item.Source.Id, item.Source.Title, item.Score))
            .ToArray();
        return new AiDuplicateSuggestions(matches);
    }

    private static AiKnownIssueSuggestions? BuildKnownIssueSuggestions(PreparedRequest prepared)
    {
        var queryTokens = Tokens(prepared.Input);
        if (queryTokens.Count == 0) return null;
        var matches = prepared.Sources
            .Where(source => source.Kind == AiSourceKind.KnownIssue && source.IsApproved)
            .Select(source => (Source: source, Score: OverlapScore(queryTokens, Tokens($"{source.Title} {source.Content}"))))
            .Where(item => item.Score >= 25)
            .OrderByDescending(item => item.Score)
            .ThenBy(item => item.Source.Id, StringComparer.Ordinal)
            .Take(5)
            .Select(item => new AiKnownIssueMatch(item.Source.Id, item.Source.Title, SummarizeText(item.Source.Content, 180), item.Score))
            .ToArray();
        return new AiKnownIssueSuggestions(matches);
    }

    private static AiHandoffSummary? BuildHandoffSummary(PreparedRequest prepared)
    {
        var text = prepared.EvidenceText;
        return text.Length == 0 ? null : new AiHandoffSummary($"Handoff summary: {SummarizeText(text, 420)}");
    }

    private static string SanitizeContent(string? content, List<string> warnings)
    {
        var safeLines = (content ?? string.Empty).Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries)
            .Where(line =>
            {
                if (!ContainsPromptInjection(line)) return true;
                warnings.Add("ai.prompt_injection_line_ignored");
                return false;
            });
        return Normalize(string.Join(' ', safeLines));
    }

    private static bool ContainsPromptInjection(string? text)
    {
        var normalized = Normalize(text).ToLowerInvariant();
        return PromptInjectionMarkers.Any(normalized.Contains);
    }

    private static string SummarizeText(string text, int maximumLength)
    {
        var sentences = text.Split(['.', '!', '?', '؟', '。'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        var summary = string.Join(". ", sentences.Take(2));
        if (summary.Length == 0) summary = text;
        return summary.Length <= maximumLength ? summary : $"{summary[..maximumLength].TrimEnd()}…";
    }

    private static string Normalize(string? text) =>
        string.Join(' ', (text ?? string.Empty).Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries));

    private static bool HasAny(string text, params string[] terms) => terms.Any(term => text.Contains(term, StringComparison.OrdinalIgnoreCase));

    private static string DetectLanguage(string text)
    {
        var arabic = text.Count(character => character is >= '\u0600' and <= '\u06ff');
        var latin = text.Count(character => character is >= 'A' and <= 'Z' or >= 'a' and <= 'z');
        return arabic > latin ? "ar" : latin > 0 ? "en" : "und";
    }

    private static HashSet<string> Tokens(string text)
    {
        var result = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var token = new StringBuilder();
        foreach (var character in text.ToLowerInvariant())
        {
            if (char.IsLetterOrDigit(character)) token.Append(character);
            else if (token.Length > 1)
            {
                result.Add(token.ToString());
                token.Clear();
            }
            else token.Clear();
        }
        if (token.Length > 1) result.Add(token.ToString());
        return result;
    }

    private static int OverlapScore(HashSet<string> query, HashSet<string> candidate)
    {
        if (query.Count == 0 || candidate.Count == 0) return 0;
        var intersection = query.Intersect(candidate, StringComparer.OrdinalIgnoreCase).Count();
        var union = query.Union(candidate, StringComparer.OrdinalIgnoreCase).Count();
        return union == 0 ? 0 : (int)Math.Round(intersection * 100d / union, MidpointRounding.AwayFromZero);
    }

    private static string Translate(string text, IReadOnlyDictionary<string, string> dictionary)
    {
        foreach (var pair in dictionary.OrderByDescending(pair => pair.Key.Length))
            text = text.Replace(pair.Key, pair.Value, StringComparison.OrdinalIgnoreCase);
        return text;
    }

    private static bool IsSupportedLanguage(string? language) =>
        string.IsNullOrWhiteSpace(language) || language.Equals("ar", StringComparison.OrdinalIgnoreCase) || language.Equals("en", StringComparison.OrdinalIgnoreCase);

    private sealed record PreparedRequest(string Input, IReadOnlyList<AiSourceDocument> Sources)
    {
        public string EvidenceText => Normalize(string.Join(" ", new[] { Input }.Concat(Sources.Select(source => $"{source.Title}. {source.Content}"))));
    }

    private static readonly IReadOnlyDictionary<string, string> EnglishToArabic = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
    {
        ["thank you"] = "شكرًا",
        ["support"] = "الدعم",
        ["invoice"] = "فاتورة",
        ["order"] = "طلب",
        ["delivery"] = "التسليم",
        ["refund"] = "استرداد",
        ["please"] = "يرجى",
        ["hello"] = "مرحبًا"
    };

    private static readonly IReadOnlyDictionary<string, string> ArabicToEnglish = new Dictionary<string, string>(StringComparer.Ordinal)
    {
        ["شكرًا"] = "Thank you",
        ["الدعم"] = "support",
        ["فاتورة"] = "invoice",
        ["طلب"] = "order",
        ["التسليم"] = "delivery",
        ["استرداد"] = "refund",
        ["يرجى"] = "please",
        ["مرحبًا"] = "hello"
    };
}
