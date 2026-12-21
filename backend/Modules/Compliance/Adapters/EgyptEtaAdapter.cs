using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Net.Http.Json;
using Modules.Compliance.Contracts;
using Shared.Contracts.Invoicing;

namespace Modules.Compliance.Adapters;

public sealed class EgyptEtaAdapter(HttpClient http, IEtaAccessTokenProvider tokens, IEtaDocumentMappingProfile mappings) : IInvoiceComplianceCountryAdapter
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);
    public ComplianceProviderCapabilities Capabilities { get; } = new("EG", "eta-einvoicing", "eta-sdk-v1", new HashSet<string>(StringComparer.Ordinal) { "Invoice", "CreditNote", "DebitNote" }, true);

    public PreparedComplianceDocument TransformAndValidate(InvoiceComplianceSnapshotContract snapshot, string? correctionExternalDocumentId = null)
    {
        var issues = new List<ComplianceIssue>();
        var mapped = mappings.Map(snapshot, correctionExternalDocumentId);
        issues.AddRange(mapped.Issues);
        if (!mappings.IsStatutorilyApproved)
            issues.Add(new("eta.mapping_pack_not_approved", "An approved versioned Egyptian ETA document mapping pack is required before a taxpayer document can be prepared."));
        if (snapshot.Direction != "Receivable") issues.Add(new("eta.b2b.direction_unsupported", "The ETA B2B adapter accepts customer documents only."));
        if (!Capabilities.DocumentTypes.Contains(snapshot.DocumentType)) issues.Add(new("eta.document_type_unsupported", "The finalized document type is not supported by the ETA B2B adapter."));
        if (snapshot.Lines.Count == 0) issues.Add(new("eta.lines_required", "The finalized document has no lines."));
        if (snapshot.Lines.Any(line => line.Taxes.Count == 0)) issues.Add(new("eta.tax_evidence_missing", "A finalized line is missing its immutable tax evidence."));
        if (string.IsNullOrWhiteSpace(snapshot.PartyEvidenceJson)) issues.Add(new("eta.party_evidence_missing", "The finalized customer evidence is missing."));
        if (snapshot.DocumentType is "CreditNote" or "DebitNote" &&
            (snapshot.CorrectionSourceInvoiceId is null || string.IsNullOrWhiteSpace(correctionExternalDocumentId)))
            issues.Add(new("eta.correction_reference_missing", "A correction document requires its original authority document reference."));

        // The mapping profile owns country-specific fields. Financial amounts remain sourced from the immutable snapshot.
        var payload = mapped.DocumentJson;
        using var json = JsonDocument.Parse(payload);
        var canonicalContent = EtaDocumentSerializer.Serialize(json.RootElement);
        var hash = Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(canonicalContent)));
        var snapshotHash = Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(JsonSerializer.Serialize(snapshot, JsonOptions))));
        return new(snapshot.DocumentType, snapshot.DocumentNumber, snapshot.SchemaVersion, snapshotHash, payload, canonicalContent, hash, issues,
            snapshot.CorrectionSourceInvoiceId, correctionExternalDocumentId);
    }

    public async Task<ComplianceExternalResult> SubmitAsync(PreparedComplianceDocument document, ReadOnlyMemory<byte> signature,
        string idempotencyKey, EtaProviderCredentials credentials, CancellationToken cancellationToken)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, "api/v1.0/documentsubmissions/");
        request.Headers.TryAddWithoutValidation("Idempotency-Key", idempotencyKey);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", await tokens.GetAccessTokenAsync(credentials, cancellationToken));
        using var baseDocument = JsonDocument.Parse(document.DocumentJson);
        var signedDocument = JsonSerializer.Deserialize<Dictionary<string, JsonElement>>(document.DocumentJson, JsonOptions)
            ?? throw new ComplianceException("compliance.payload_invalid", "The regulatory document could not be prepared.");
        signedDocument["signatures"] = JsonSerializer.SerializeToElement(new[] { new { type = "I", value = Convert.ToBase64String(signature.Span) } }, JsonOptions);
        request.Content = JsonContent.Create(new { documents = new[] { signedDocument } }, options: JsonOptions);
        try
        {
            using var response = await http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancellationToken);
            var content = await response.Content.ReadAsStringAsync(cancellationToken);
            if (response.StatusCode == System.Net.HttpStatusCode.Accepted)
            {
                using var json = JsonDocument.Parse(content);
                var root = json.RootElement;
                if (root.TryGetProperty("rejectedDocuments", out var rejected) && rejected.ValueKind == JsonValueKind.Array && rejected.GetArrayLength() > 0)
                    return new(ComplianceDocumentState.Rejected, SafeCode: "eta.document_rejected", SafeMessage: "The authority rejected the document at submission validation.", OccurredAt: DateTimeOffset.UtcNow);
                if (!root.TryGetProperty("acceptedDocuments", out var accepted) || accepted.ValueKind != JsonValueKind.Array || accepted.GetArrayLength() != 1)
                    return new(ComplianceDocumentState.Unknown, SafeCode: "eta.acceptance_identity_missing", SafeMessage: "The authority response did not identify the submitted document. Reconciliation is required.");
                if (!string.Equals(ReadString(accepted[0], "internalId"), document.InternalDocumentId, StringComparison.Ordinal))
                    return new(ComplianceDocumentState.Unknown, SafeCode: "eta.acceptance_identity_mismatch", SafeMessage: "The authority response did not match the submitted document. Reconciliation is required.");
                return new(ComplianceDocumentState.PendingValidation,
                    root.TryGetProperty("submissionUUID", out var submission) ? submission.GetString() : null,
                    accepted[0].TryGetProperty("uuid", out var uuid) ? uuid.GetString() : null,
                    accepted[0].TryGetProperty("longId", out var longId) ? longId.GetString() : null,
                    SafeMessage: "The authority accepted the request for asynchronous validation.", OccurredAt: DateTimeOffset.UtcNow);
            }
            if (response.StatusCode == System.Net.HttpStatusCode.UnprocessableEntity && content.Contains("DuplicateSubmission", StringComparison.OrdinalIgnoreCase))
                return new(ComplianceDocumentState.Unknown, SafeCode: "eta.duplicate_requires_reconciliation", SafeMessage: "The authority reported a duplicate. Reconcile the original submission before retrying.");
            return new(ComplianceDocumentState.Rejected, SafeCode: $"eta.http_{(int)response.StatusCode}", SafeMessage: "The authority did not accept the submission. Review validation details and reconcile before retrying.");
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            return new(ComplianceDocumentState.Unknown, SafeCode: "eta.outcome_unknown", SafeMessage: "The submission outcome is unknown. Reconcile with the authority before retrying.");
        }
        catch (HttpRequestException)
        {
            return new(ComplianceDocumentState.Unknown, SafeCode: "eta.transport_outcome_unknown", SafeMessage: "The connection ended during submission. Reconcile with the authority before retrying.");
        }
    }

    public async Task<ComplianceExternalResult> ReconcileAsync(string internalDocumentId, DateOnly issueDate, string? externalSubmissionId,
        string? externalDocumentId, EtaProviderCredentials credentials, CancellationToken cancellationToken)
    {
        var token = await tokens.GetAccessTokenAsync(credentials, cancellationToken);
        var path = !string.IsNullOrWhiteSpace(externalDocumentId)
            ? $"api/v1.0/documents/{Uri.EscapeDataString(externalDocumentId)}/raw"
            : $"api/v1.0/documents/search?issueDateFrom={Uri.EscapeDataString(issueDate.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture) + "T00:00:00Z")}&issueDateTo={Uri.EscapeDataString(issueDate.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture) + "T23:59:59Z")}&direction=Sent&internalID={Uri.EscapeDataString(internalDocumentId)}";
        using var request = new HttpRequestMessage(HttpMethod.Get, path);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        using var response = await http.SendAsync(request, cancellationToken);
        if (!response.IsSuccessStatusCode) return new(ComplianceDocumentState.Unknown, SafeCode: "eta.reconciliation_unavailable", SafeMessage: "The authority status could not be confirmed.");
        using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync(cancellationToken));
        var root = json.RootElement;
        var document = root;
        if (string.IsNullOrWhiteSpace(externalDocumentId))
        {
            if (!root.TryGetProperty("result", out var results) || results.ValueKind != JsonValueKind.Array)
                return new(ComplianceDocumentState.Unknown, SafeCode: "eta.reconciliation_identity_missing", SafeMessage: "The authority search did not return a document result.");
            var matches = results.EnumerateArray().Where(item => item.TryGetProperty("internalId", out var id) && string.Equals(id.GetString(), internalDocumentId, StringComparison.Ordinal)).Take(2).ToArray();
            if (matches.Length > 1)
                return new(ComplianceDocumentState.Unknown, SafeCode: "eta.reconciliation_ambiguous", SafeMessage: "The authority returned multiple matching documents. Manual reconciliation is required.");
            var match = matches.FirstOrDefault();
            if (match.ValueKind != JsonValueKind.Object)
                return new(ComplianceDocumentState.Unknown, SafeCode: "eta.reconciliation_not_found", SafeMessage: "The authority has not confirmed a matching document.");
            document = match;
            externalDocumentId = ReadString(match, "uuid");
            externalSubmissionId = ReadString(match, "submissionUUID") ?? externalSubmissionId;
        }
        var status = ReadString(document, "status");
        var mapped = status?.ToLowerInvariant() switch
        {
            "valid" => ComplianceDocumentState.Valid,
            "invalid" => ComplianceDocumentState.Invalid,
            "rejected" => ComplianceDocumentState.Rejected,
            "cancelled" => ComplianceDocumentState.Cancelled,
            "submitted" => ComplianceDocumentState.PendingValidation,
            _ => ComplianceDocumentState.Unknown
        };
        return new(mapped, externalSubmissionId ?? ReadString(document, "submissionUUID"), externalDocumentId ?? ReadString(document, "uuid"),
            ReadString(document, "longId"), SafeMessage: "Status reconciled from the authority.", OccurredAt: DateTimeOffset.UtcNow);
    }

    public async Task<ComplianceExternalResult> CancelAsync(string externalDocumentId, string reason, EtaProviderCredentials credentials, CancellationToken cancellationToken)
    {
        using var request = new HttpRequestMessage(HttpMethod.Put, $"api/v1.0/documents/state/{Uri.EscapeDataString(externalDocumentId)}/state")
        { Content = JsonContent.Create(new { status = "cancelled", reason }) };
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", await tokens.GetAccessTokenAsync(credentials, cancellationToken));
        using var response = await http.SendAsync(request, cancellationToken);
        return response.IsSuccessStatusCode
            ? new(ComplianceDocumentState.CancelPending, DocumentId: externalDocumentId, SafeMessage: "Cancellation request submitted for authority processing.", OccurredAt: DateTimeOffset.UtcNow)
            : new(ComplianceDocumentState.Rejected, SafeCode: "eta.cancellation_rejected", SafeMessage: "The authority did not accept the cancellation request.");
    }

    private static string? ReadString(JsonElement element, string name) => element.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;
}
