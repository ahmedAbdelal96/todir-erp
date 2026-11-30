using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Npgsql;
using NpgsqlTypes;
using Modules.Support.DTOs;
using Modules.Support.Entities;
using Shared.Primitives.Identifiers;

namespace Modules.Support.Repositories;

/// <summary>Stages, validates, and commits legacy Support facts without manufacturing customers, messages, or SLA outcomes.</summary>
public sealed class SupportLegacyImportRepository(NpgsqlDataSource dataSource)
{
    private const int MaximumRows = 500;
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);
    private static readonly HashSet<string> WarningCodes = ["support.import_unknown_requester", "support.import_historical_sla_unknown", "support.import_agent_unmapped"];
    private static readonly HashSet<string> States = ["Open", "InProgress", "Waiting", "Resolved", "Closed"];
    private static readonly HashSet<string> Priorities = ["Low", "Normal", "High", "Urgent"];
    private static readonly HashSet<string> Severities = ["Minor", "Normal", "Major", "Critical"];
    private static readonly HashSet<string> Channels = ["Manual", "Email", "WhatsApp", "Phone", "Portal", "Chat"];

    public async Task<SupportLegacyImportBatchView> PreviewAsync(TenantId tenantId, Guid actorId, SupportLegacyImportRequest request, CancellationToken ct)
    {
        ValidateEnvelope(request);
        var source = request.SourceSystem.Trim();
        var batchReference = request.BatchReference.Trim();
        var fileHash = request.FileSha256.Trim().ToLowerInvariant();
        var batchId = StableGuid($"support-import:{tenantId.Value:D}:{source.ToLowerInvariant()}:{batchReference}:{fileHash}");
        await using var connection = await dataSource.OpenConnectionAsync(ct);
        await using var transaction = await connection.BeginTransactionAsync(ct);
        await SetTenantAsync(connection, transaction, tenantId, ct);

        await using (var existing = new NpgsqlCommand("select file_sha256 from business_support.support_legacy_import_batch where tenant_id=$1 and id=$2", connection, transaction))
        {
            Add(existing, tenantId.Value, batchId);
            var existingHash = await existing.ExecuteScalarAsync(ct) as string;
            if (existingHash is not null)
            {
                if (!string.Equals(existingHash, fileHash, StringComparison.OrdinalIgnoreCase)) throw new SupportException("support.import_batch_conflict");
                await transaction.CommitAsync(ct);
                return await GetBatchAsync(tenantId, batchId, "Preview", ct);
            }
        }

        var fileId = StableGuid($"support-import-file:{tenantId.Value:D}:{source.ToLowerInvariant()}:{batchReference}:{fileHash}");
        var mapping = JsonSerializer.Serialize(new { sourceSystem = source, batchReference, fileSha256 = fileHash, importer = "support-legacy" });
        await using (var platformBatch = new NpgsqlCommand("insert into platform.import_batch(id,tenant_id,module_id,importer_id,status,file_id,mapping_json,progress,created_by,created_at) values($1,$2,'support','support-legacy','Preview',$3,$4::jsonb,0,$5,now()) on conflict (tenant_id,id) do nothing", connection, transaction))
        {
            Add(platformBatch, batchId, tenantId.Value, fileId, mapping, actorId);
            await platformBatch.ExecuteNonQueryAsync(ct);
        }
        await using (var batch = new NpgsqlCommand("insert into business_support.support_legacy_import_batch(tenant_id,id,legal_entity_id,source_system,batch_reference,file_sha256,total_rows,created_by) values($1,$2,$3,$4,$5,$6,$7,$8)", connection, transaction))
        {
            Add(batch, tenantId.Value, batchId, request.LegalEntityId, source, batchReference, fileHash, request.Rows.Count, actorId);
            await batch.ExecuteNonQueryAsync(ct);
        }

        var rowNumber = 0;
        var seenReferences = new HashSet<string>(StringComparer.Ordinal);
        var seenExternalIds = new HashSet<string>(StringComparer.Ordinal);
        foreach (var row in request.Rows)
        {
            rowNumber++;
            var issues = ValidateRow(row, seenReferences, seenExternalIds);
            var unknownRequester = string.IsNullOrWhiteSpace(row.RequesterAddress);
            if (unknownRequester) issues.Add("support.import_unknown_requester");
            issues.Add("support.import_historical_sla_unknown");
            if (!string.IsNullOrWhiteSpace(row.ExternalAgentReference) && await ResolveAgentAsync(connection, transaction, tenantId, row.ExternalAgentReference.Trim(), ct) is null)
                issues.Add("support.import_agent_unmapped");
            var payload = JsonSerializer.Serialize(row, JsonOptions);
            var payloadHash = Hash(payload);
            var status = HasErrors(issues) ? "Rejected" : "Ready";
            await using var insert = new NpgsqlCommand("insert into business_support.support_legacy_import_row(tenant_id,id,batch_id,row_number,row_reference,external_case_id,payload,payload_sha256,status,issue_codes,unknown_requester,historical_sla_status) values($1,$2,$3,$4,$5,$6,$7::jsonb,$8,$9,$10::jsonb,$11,'Unknown')", connection, transaction);
            Add(insert, tenantId.Value, StableGuid($"support-import-row:{batchId:D}:{row.RowReference}"), batchId, rowNumber, row.RowReference.Trim(), row.ExternalCaseId.Trim(), payload, payloadHash, status, JsonSerializer.Serialize(issues), unknownRequester);
            await insert.ExecuteNonQueryAsync(ct);
        }
        await UpdateBatchStatusAsync(connection, transaction, tenantId, batchId, "Previewed", ct);
        await transaction.CommitAsync(ct);
        return await GetBatchAsync(tenantId, batchId, "Preview", ct);
    }

    public async Task<SupportLegacyImportBatchView> ValidateAsync(TenantId tenantId, Guid batchId, CancellationToken ct)
    {
        await using var connection = await dataSource.OpenConnectionAsync(ct);
        await using var transaction = await connection.BeginTransactionAsync(ct);
        await SetTenantAsync(connection, transaction, tenantId, ct);
        var batch = await ReadBatchHeaderAsync(connection, transaction, tenantId, batchId, ct);
        if (batch is null) throw new SupportException("support.import_batch_not_found");
        if (batch.Status is "Committed" or "Replayed") { await transaction.CommitAsync(ct); return await GetBatchAsync(tenantId, batchId, "Validate", ct); }
        var rows = await ReadStagedRowsAsync(connection, transaction, tenantId, batchId, ct);
        var hasErrors = false;
        foreach (var staged in rows)
        {
            var row = DeserializeRow(staged.Payload);
            var issues = ValidateRow(row, new HashSet<string>(StringComparer.Ordinal), new HashSet<string>(StringComparer.Ordinal));
            if (string.IsNullOrWhiteSpace(row.RequesterAddress)) issues.Add("support.import_unknown_requester");
            issues.Add("support.import_historical_sla_unknown");
            if (!string.IsNullOrWhiteSpace(row.ExternalAgentReference) && await ResolveAgentAsync(connection, transaction, tenantId, row.ExternalAgentReference.Trim(), ct) is null)
                issues.Add("support.import_agent_unmapped");
            var existing = await ReadCaseReferenceAsync(connection, transaction, tenantId, batch.SourceSystem, row.ExternalCaseId.Trim(), ct);
            var status = "Ready";
            if (existing is not null)
            {
                if (existing.Value.PayloadHash == staged.PayloadHash) status = "AlreadyImported";
                else issues.Add("support.import_duplicate_case_id");
            }
            hasErrors |= HasErrors(issues);
            if (HasErrors(issues)) status = "Rejected";
            await UpdateRowValidationAsync(connection, transaction, tenantId, staged.Id, status, issues, existing?.CaseId, ct);
        }
        await UpdateBatchStatusAsync(connection, transaction, tenantId, batchId, hasErrors ? "ValidationFailed" : "Validated", ct);
        await transaction.CommitAsync(ct);
        return await GetBatchAsync(tenantId, batchId, "Validate", ct);
    }

    public async Task<SupportLegacyImportBatchView> CommitAsync(TenantId tenantId, Guid actorId, Guid batchId, CancellationToken ct)
        => await CommitCoreAsync(tenantId, actorId, batchId, false, ct);

    public async Task<SupportLegacyImportBatchView> ReplayAsync(TenantId tenantId, Guid actorId, Guid batchId, CancellationToken ct)
        => await CommitCoreAsync(tenantId, actorId, batchId, true, ct);

    public async Task<SupportLegacyImportReconciliationView> GetReconciliationAsync(TenantId tenantId, Guid batchId, CancellationToken ct)
    {
        await using var connection = await dataSource.OpenConnectionAsync(ct);
        await using var transaction = await connection.BeginTransactionAsync(ct);
        await SetTenantAsync(connection, transaction, tenantId, ct);
        var batch = await ReadBatchHeaderAsync(connection, transaction, tenantId, batchId, ct) ?? throw new SupportException("support.import_batch_not_found");
        await using var command = new NpgsqlCommand("select count(*)::int, count(*) filter(where r.status='Imported')::int, count(*) filter(where r.status='AlreadyImported')::int, count(*) filter(where r.status='Rejected')::int, coalesce(sum(r.imported_message_count),0)::int, count(*) filter(where r.unknown_requester)::int, count(*) filter(where r.historical_sla_status='Unknown')::int, (select count(*)::int from business_support.support_legacy_case_reference x join business_support.support_case c on c.tenant_id=x.tenant_id and c.id=x.case_id where x.tenant_id=$1 and x.batch_id=$2 and c.status in ('Open','InProgress','Waiting')) from business_support.support_legacy_import_row r where r.tenant_id=$1 and r.batch_id=$2", connection, transaction);
        Add(command, tenantId.Value, batchId);
        await using var reader = await command.ExecuteReaderAsync(ct);
        if (!await reader.ReadAsync(ct)) throw new SupportException("support.import_reconciliation_unavailable");
        var result = new SupportLegacyImportReconciliationView(batchId, batch.SourceSystem, batch.BatchReference, reader.GetInt32(0), reader.GetInt32(1), reader.GetInt32(2), reader.GetInt32(3), reader.GetInt32(4), 0, reader.GetInt32(7), reader.GetInt32(5), reader.GetInt32(6), "Unknown / Not Imported; the legacy source did not provide reconstructable SLA policy and event evidence.");
        await reader.CloseAsync();
        await transaction.CommitAsync(ct);
        return result;
    }

    private async Task<SupportLegacyImportBatchView> CommitCoreAsync(TenantId tenantId, Guid actorId, Guid batchId, bool replay, CancellationToken ct)
    {
        await using var connection = await dataSource.OpenConnectionAsync(ct);
        await using var transaction = await connection.BeginTransactionAsync(ct);
        await SetTenantAsync(connection, transaction, tenantId, ct);
        var batch = await ReadBatchHeaderAsync(connection, transaction, tenantId, batchId, ct) ?? throw new SupportException("support.import_batch_not_found");
        if (batch.Status is "Committed" or "Replayed")
        {
            await transaction.CommitAsync(ct);
            return await GetBatchAsync(tenantId, batchId, replay ? "Replay" : "Commit", ct);
        }
        if (batch.Status != "Validated") throw new SupportException(batch.Status == "ValidationFailed" ? "support.import_validation_failed" : "support.import_validation_required");
        var rows = await ReadStagedRowsAsync(connection, transaction, tenantId, batchId, ct);
        foreach (var staged in rows.Where(row => row.Status == "Ready"))
        {
            var row = DeserializeRow(staged.Payload);
            await using (var advisory = new NpgsqlCommand("select pg_advisory_xact_lock(hashtextextended($1,0))", connection, transaction))
            {
                advisory.Parameters.AddWithValue($"{batch.SourceSystem}:{row.ExternalCaseId.Trim()}");
                await advisory.ExecuteNonQueryAsync(ct);
            }
            var existing = await ReadCaseReferenceAsync(connection, transaction, tenantId, batch.SourceSystem, row.ExternalCaseId.Trim(), ct);
            if (existing is not null)
            {
                if (existing.Value.PayloadHash != staged.PayloadHash) throw new SupportException("support.import_duplicate_case_id");
                await UpdateRowImportedAsync(connection, transaction, tenantId, staged.Id, "AlreadyImported", existing.Value.CaseId, 0, ct);
                continue;
            }
            var (customerPartyId, externalIdentityId, unknownRequester) = await ResolveRequesterAsync(connection, transaction, tenantId, batch.SourceSystem, row, ct);
            var agentId = string.IsNullOrWhiteSpace(row.ExternalAgentReference) ? null : await ResolveAgentAsync(connection, transaction, tenantId, row.ExternalAgentReference.Trim(), ct);
            var caseId = StableGuid($"support-legacy-case:{tenantId.Value:D}:{batch.SourceSystem.ToLowerInvariant()}:{row.ExternalCaseId.Trim()}");
            var conversationId = StableGuid($"support-legacy-conversation:{caseId:D}");
            var caseNumber = $"LEGACY-{Hash($"{batch.SourceSystem}:{row.ExternalCaseId}")[..16].ToUpperInvariant()}";
            var createdAt = row.OriginalCreatedAt;
            var updatedAt = row.OriginalUpdatedAt ?? createdAt;
            var resolvedAt = row.OriginalResolvedAt ?? (row.State is "Resolved" or "Closed" ? row.OriginalClosedAt : null);
            var closedAt = row.State == "Closed" ? row.OriginalClosedAt ?? resolvedAt : null;
            await using (var insertCase = new NpgsqlCommand("insert into business_support.support_case(tenant_id,id,legal_entity_id,case_number,customer_party_id,requester_contact_id,subject,status,priority,severity,channel,assigned_agent_id,creation_idempotency_key,created_by,created_at,updated_at,waiting_on,resolved_at,closed_at,requester_external_identity_id) values($1,$2,$3,$4,$5,null,$6,$7,$8,$9,$10,$11,$12,$13,$14,$15,$16,$17,$18,$19)", connection, transaction))
            {
                Add(insertCase, tenantId.Value, caseId, batch.LegalEntityId, caseNumber, (object?)customerPartyId ?? DBNull.Value, row.Subject.Trim(), row.State, row.Priority, row.Severity, row.Channel, (object?)agentId ?? DBNull.Value, $"legacy:{batch.SourceSystem}:{row.ExternalCaseId}", actorId, createdAt, updatedAt, row.State == "Waiting" ? row.WaitingOn : null, (object?)resolvedAt ?? DBNull.Value, (object?)closedAt ?? DBNull.Value, (object?)externalIdentityId ?? DBNull.Value);
                await insertCase.ExecuteNonQueryAsync(ct);
            }
            await using (var history = new NpgsqlCommand("insert into business_support.support_case_state_history(tenant_id,id,case_id,from_status,to_status,reason,actor_id,occurred_at) values($1,$2,$3,null,$4,'legacy_import',$5,$6)", connection, transaction))
            {
                Add(history, tenantId.Value, StableGuid($"support-legacy-history:{caseId:D}"), caseId, row.State, actorId, createdAt);
                await history.ExecuteNonQueryAsync(ct);
            }
            await using (var conversation = new NpgsqlCommand("insert into business_support.support_conversation(tenant_id,id,case_id,channel,external_thread_key,created_at,last_activity_at) values($1,$2,$3,$4,$5,$6,$7)", connection, transaction))
            {
                Add(conversation, tenantId.Value, conversationId, caseId, row.Channel, $"{batch.SourceSystem}:{row.ExternalCaseId}", createdAt, updatedAt);
                await conversation.ExecuteNonQueryAsync(ct);
            }
            var importedMessages = 0;
            foreach (var message in row.Messages)
            {
                var messageId = StableGuid($"support-legacy-message:{tenantId.Value:D}:{batch.SourceSystem.ToLowerInvariant()}:{message.MessageReference.Trim()}");
                var visibility = message.Visibility == "Internal" ? "Internal" : "Customer";
                var authorType = visibility == "Internal" ? "Agent" : "Customer";
                var messageAuthor = authorType == "Agent" && !string.IsNullOrWhiteSpace(message.SenderExternalReference) ? await ResolveAgentAsync(connection, transaction, tenantId, message.SenderExternalReference.Trim(), ct) : null;
                await using var insertMessage = new NpgsqlCommand("insert into business_support.support_message(tenant_id,id,conversation_id,case_id,visibility,author_type,author_id,text_body,idempotency_key,created_at,channel,external_message_reference,original_text_body) values($1,$2,$3,$4,$5,$6,$7,$8,$9,$10,$11,$12,$8)", connection, transaction);
                Add(insertMessage, tenantId.Value, messageId, conversationId, caseId, visibility, authorType, (object?)messageAuthor ?? DBNull.Value, message.Text.Trim(), $"legacy:{batch.SourceSystem}:{message.MessageReference}", message.OriginalCreatedAt, Channels.Contains(message.Channel) ? message.Channel : row.Channel, $"{batch.SourceSystem}:{message.MessageReference}");
                await insertMessage.ExecuteNonQueryAsync(ct);
                await using var messageRef = new NpgsqlCommand("insert into business_support.support_legacy_message_reference(tenant_id,id,source_system,external_message_id,external_case_id,batch_id,case_id,message_id,original_created_at) values($1,$2,$3,$4,$5,$6,$7,$8,$9)", connection, transaction);
                Add(messageRef, tenantId.Value, StableGuid($"support-legacy-message-ref:{tenantId.Value:D}:{batch.SourceSystem}:{message.MessageReference}"), batch.SourceSystem, message.MessageReference.Trim(), row.ExternalCaseId.Trim(), batchId, caseId, messageId, message.OriginalCreatedAt);
                await messageRef.ExecuteNonQueryAsync(ct);
                importedMessages++;
            }
            await using (var caseRef = new NpgsqlCommand("insert into business_support.support_legacy_case_reference(tenant_id,id,source_system,external_case_id,batch_id,case_id,payload_sha256,original_created_at,original_updated_at,unknown_requester,historical_sla_status) values($1,$2,$3,$4,$5,$6,$7,$8,$9,$10,'Unknown')", connection, transaction))
            {
                Add(caseRef, tenantId.Value, StableGuid($"support-legacy-case-ref:{tenantId.Value:D}:{batch.SourceSystem}:{row.ExternalCaseId}"), batch.SourceSystem, row.ExternalCaseId.Trim(), batchId, caseId, staged.PayloadHash, createdAt, (object?)row.OriginalUpdatedAt ?? DBNull.Value, unknownRequester);
                await caseRef.ExecuteNonQueryAsync(ct);
            }
            await UpdateRowImportedAsync(connection, transaction, tenantId, staged.Id, "Imported", caseId, importedMessages, ct);
        }
        await UpdateBatchStatusAsync(connection, transaction, tenantId, batchId, replay ? "Replayed" : "Committed", ct);
        await using (var platform = new NpgsqlCommand("update platform.import_batch set status='Completed',progress=100 where tenant_id=$1 and id=$2", connection, transaction))
        {
            Add(platform, tenantId.Value, batchId);
            await platform.ExecuteNonQueryAsync(ct);
        }
        await transaction.CommitAsync(ct);
        return await GetBatchAsync(tenantId, batchId, replay ? "Replay" : "Commit", ct);
    }

    private static void ValidateEnvelope(SupportLegacyImportRequest request)
    {
        if (request.LegalEntityId == Guid.Empty || string.IsNullOrWhiteSpace(request.SourceSystem) || request.SourceSystem.Trim().Length > 80 || string.IsNullOrWhiteSpace(request.BatchReference) || request.BatchReference.Trim().Length > 160)
            throw new SupportException("support.import_envelope_invalid");
        if (request.FileSha256 is null || request.FileSha256.Trim().Length != 64 || !request.FileSha256.Trim().All(Uri.IsHexDigit)) throw new SupportException("support.import_file_hash_invalid");
        if (request.Rows is null || request.Rows.Count is < 1 or > MaximumRows) throw new SupportException("support.import_row_count_invalid");
    }

    private static List<string> ValidateRow(SupportLegacyCaseImportRow row, HashSet<string> references, HashSet<string> externalIds)
    {
        var issues = new List<string>();
        var rowReference = row.RowReference?.Trim() ?? string.Empty;
        var externalId = row.ExternalCaseId?.Trim() ?? string.Empty;
        if (string.IsNullOrWhiteSpace(rowReference) || rowReference.Length > 160 || !references.Add(rowReference)) issues.Add("support.import_row_reference_invalid");
        if (string.IsNullOrWhiteSpace(externalId) || externalId.Length > 160 || !externalIds.Add(externalId)) issues.Add("support.import_external_case_id_invalid");
        if (string.IsNullOrWhiteSpace(row.Subject) || row.Subject.Trim().Length > 500) issues.Add("support.import_subject_invalid");
        if (!States.Contains(row.State)) issues.Add("support.import_state_invalid");
        if (!Priorities.Contains(row.Priority)) issues.Add("support.import_priority_invalid");
        if (!Severities.Contains(row.Severity)) issues.Add("support.import_severity_invalid");
        if (!Channels.Contains(row.Channel)) issues.Add("support.import_channel_invalid");
        if (row.OriginalCreatedAt == default || row.OriginalCreatedAt > DateTimeOffset.UtcNow.AddMinutes(1)) issues.Add("support.import_created_at_invalid");
        if (row.State == "Waiting" && string.IsNullOrWhiteSpace(row.WaitingOn)) issues.Add("support.import_waiting_on_required");
        if (row.Messages is null || row.Messages.Count > 100) issues.Add("support.import_message_count_invalid");
        if (row.Messages is not null)
        {
            var messageIds = new HashSet<string>(StringComparer.Ordinal);
            foreach (var message in row.Messages)
            {
                if (string.IsNullOrWhiteSpace(message.MessageReference) || !messageIds.Add(message.MessageReference.Trim())) issues.Add("support.import_message_reference_invalid");
                if (string.IsNullOrWhiteSpace(message.Text) || message.Text.Length > 100_000) issues.Add("support.import_message_text_invalid");
                if (message.Visibility is not ("Customer" or "Internal")) issues.Add("support.import_message_visibility_invalid");
                if (message.OriginalCreatedAt == default) issues.Add("support.import_message_created_at_invalid");
            }
        }
        return issues;
    }

    private static bool HasErrors(IEnumerable<string> issues) => issues.Any(issue => !WarningCodes.Contains(issue));

    private static SupportLegacyCaseImportRow DeserializeRow(string payload) => JsonSerializer.Deserialize<SupportLegacyCaseImportRow>(payload, JsonOptions) ?? throw new SupportException("support.import_payload_invalid");

    private static async Task<(Guid? CustomerPartyId, Guid? ExternalIdentityId, bool UnknownRequester)> ResolveRequesterAsync(NpgsqlConnection connection, NpgsqlTransaction transaction, TenantId tenantId, string sourceSystem, SupportLegacyCaseImportRow row, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(row.RequesterAddress)) return (null, null, true);
        var normalized = row.RequesterAddress.Trim().ToLowerInvariant();
        var identityChannel = IdentityChannel(row.Channel, normalized);
        await using (var existing = new NpgsqlCommand("select id,linked_party_id from business_support.support_external_identity where tenant_id=$1 and channel=$2 and normalized_address=$3", connection, transaction))
        {
            Add(existing, tenantId.Value, identityChannel, normalized);
            await using var reader = await existing.ExecuteReaderAsync(ct);
            if (await reader.ReadAsync(ct)) return (reader.IsDBNull(1) ? null : reader.GetGuid(1), reader.GetGuid(0), reader.IsDBNull(1));
        }
        var identityId = StableGuid($"support-legacy-identity:{tenantId.Value:D}:{identityChannel}:{normalized}");
        await using (var insert = new NpgsqlCommand("insert into business_support.support_external_identity(tenant_id,id,channel,normalized_address,display_name,provider_identity_ref,verification_state) values($1,$2,$3,$4,$5,$6,'Unverified') on conflict (tenant_id,channel,normalized_address) do nothing", connection, transaction))
        {
            Add(insert, tenantId.Value, identityId, identityChannel, normalized, (object?)row.RequesterDisplayName ?? DBNull.Value, $"{sourceSystem}:{row.ExternalCaseId}");
            await insert.ExecuteNonQueryAsync(ct);
        }
        return (null, identityId, true);
    }

    private static async Task<Guid?> ResolveAgentAsync(NpgsqlConnection connection, NpgsqlTransaction transaction, TenantId tenantId, string externalReference, CancellationToken ct)
    {
        if (Guid.TryParse(externalReference, out var identityId))
        {
            await using var byId = new NpgsqlCommand("select id from platform.identity where tenant_id=$1 and id=$2 and status='Active'", connection, transaction);
            Add(byId, tenantId.Value, identityId);
            if (await byId.ExecuteScalarAsync(ct) is Guid matched) return matched;
        }
        await using var command = new NpgsqlCommand("select id from platform.identity where tenant_id=$1 and status='Active' and (login_prefix=$2 or normalized_email=$2) limit 1", connection, transaction);
        Add(command, tenantId.Value, externalReference.ToLowerInvariant());
        return await command.ExecuteScalarAsync(ct) as Guid?;
    }

    private static string IdentityChannel(string channel, string address) => channel switch
    {
        "Email" => "Email",
        "WhatsApp" => "WhatsApp",
        "Phone" => "Phone",
        "Portal" => "Portal",
        _ when address.Contains('@', StringComparison.Ordinal) => "Email",
        _ => "WebForm"
    };

    private static async Task<ImportBatchHeader?> ReadBatchHeaderAsync(NpgsqlConnection connection, NpgsqlTransaction transaction, TenantId tenantId, Guid batchId, CancellationToken ct)
    {
        await using var command = new NpgsqlCommand("select id,legal_entity_id,source_system,batch_reference,file_sha256,status from business_support.support_legacy_import_batch where tenant_id=$1 and id=$2 for update", connection, transaction);
        Add(command, tenantId.Value, batchId);
        await using var reader = await command.ExecuteReaderAsync(ct);
        if (!await reader.ReadAsync(ct)) return null;
        return new(reader.GetGuid(0), reader.GetGuid(1), reader.GetString(2), reader.GetString(3), reader.GetString(4), reader.GetString(5));
    }

    private static async Task<List<StagedRow>> ReadStagedRowsAsync(NpgsqlConnection connection, NpgsqlTransaction transaction, TenantId tenantId, Guid batchId, CancellationToken ct)
    {
        await using var command = new NpgsqlCommand("select id,row_reference,external_case_id,payload::text,payload_sha256,status from business_support.support_legacy_import_row where tenant_id=$1 and batch_id=$2 order by row_number,id", connection, transaction);
        Add(command, tenantId.Value, batchId);
        await using var reader = await command.ExecuteReaderAsync(ct);
        var rows = new List<StagedRow>();
        while (await reader.ReadAsync(ct)) rows.Add(new(reader.GetGuid(0), reader.GetString(1), reader.GetString(2), reader.GetString(3), reader.GetString(4), reader.GetString(5)));
        return rows;
    }

    private static async Task<(Guid CaseId, string PayloadHash)?> ReadCaseReferenceAsync(NpgsqlConnection connection, NpgsqlTransaction transaction, TenantId tenantId, string sourceSystem, string externalCaseId, CancellationToken ct)
    {
        await using var command = new NpgsqlCommand("select case_id,payload_sha256 from business_support.support_legacy_case_reference where tenant_id=$1 and source_system=$2 and external_case_id=$3", connection, transaction);
        Add(command, tenantId.Value, sourceSystem, externalCaseId);
        await using var reader = await command.ExecuteReaderAsync(ct);
        return await reader.ReadAsync(ct) ? (reader.GetGuid(0), reader.GetString(1)) : null;
    }

    private static async Task UpdateRowValidationAsync(NpgsqlConnection connection, NpgsqlTransaction transaction, TenantId tenantId, Guid rowId, string status, IReadOnlyCollection<string> issues, Guid? existingCaseId, CancellationToken ct)
    {
        await using var command = new NpgsqlCommand("update business_support.support_legacy_import_row set status=$1,issue_codes=$2::jsonb,imported_case_id=coalesce($3,imported_case_id),unknown_requester=$4,historical_sla_status='Unknown' where tenant_id=$5 and id=$6", connection, transaction);
        Add(command, status, JsonSerializer.Serialize(issues), (object?)existingCaseId ?? DBNull.Value, issues.Contains("support.import_unknown_requester"), tenantId.Value, rowId);
        await command.ExecuteNonQueryAsync(ct);
    }

    private static async Task UpdateRowImportedAsync(NpgsqlConnection connection, NpgsqlTransaction transaction, TenantId tenantId, Guid rowId, string status, Guid caseId, int messages, CancellationToken ct)
    {
        await using var command = new NpgsqlCommand("update business_support.support_legacy_import_row set status=$1,imported_case_id=$2,imported_message_count=$3 where tenant_id=$4 and id=$5", connection, transaction);
        Add(command, status, caseId, messages, tenantId.Value, rowId);
        await command.ExecuteNonQueryAsync(ct);
    }

    private static async Task UpdateBatchStatusAsync(NpgsqlConnection connection, NpgsqlTransaction transaction, TenantId tenantId, Guid batchId, string status, CancellationToken ct)
    {
        await using var command = new NpgsqlCommand("update business_support.support_legacy_import_batch b set status=$1,total_rows=x.total_rows,imported_rows=x.imported_rows,already_imported_rows=x.already_imported_rows,error_rows=x.error_rows,message_count=x.message_count,committed_at=case when $1 in ('Committed','Replayed') then now() else b.committed_at end from (select count(*)::int total_rows,count(*) filter(where status='Imported')::int imported_rows,count(*) filter(where status='AlreadyImported')::int already_imported_rows,count(*) filter(where status='Rejected')::int error_rows,coalesce(sum(imported_message_count),0)::int message_count from business_support.support_legacy_import_row where tenant_id=$2 and batch_id=$3) x where b.tenant_id=$2 and b.id=$3", connection, transaction);
        Add(command, status, tenantId.Value, batchId);
        await command.ExecuteNonQueryAsync(ct);
    }

    private async Task<SupportLegacyImportBatchView> GetBatchAsync(TenantId tenantId, Guid batchId, string operation, CancellationToken ct)
    {
        await using var connection = await dataSource.OpenConnectionAsync(ct);
        await using var transaction = await connection.BeginTransactionAsync(ct);
        await SetTenantAsync(connection, transaction, tenantId, ct);
        var batch = await ReadBatchHeaderAsync(connection, transaction, tenantId, batchId, ct) ?? throw new SupportException("support.import_batch_not_found");
        await using var command = new NpgsqlCommand("select row_reference,external_case_id,status,issue_codes::text,imported_case_id,imported_message_count,unknown_requester,historical_sla_status from business_support.support_legacy_import_row where tenant_id=$1 and batch_id=$2 order by row_number,id", connection, transaction);
        Add(command, tenantId.Value, batchId);
        await using var reader = await command.ExecuteReaderAsync(ct);
        var rows = new List<SupportLegacyImportRowView>();
        while (await reader.ReadAsync(ct)) rows.Add(new(reader.GetString(0), reader.GetString(1), reader.GetString(2), JsonSerializer.Deserialize<string[]>(reader.GetString(3), JsonOptions) ?? [], reader.IsDBNull(4) ? null : reader.GetGuid(4), reader.GetInt32(5), reader.GetBoolean(6), reader.GetString(7)));
        await reader.CloseAsync();
        await transaction.CommitAsync(ct);
        var count = rows.Count;
        return new(batch.Id, batch.SourceSystem, batch.BatchReference, batch.Status, count, rows.Count(row => row.Status == "Imported"), rows.Count(row => row.Status == "AlreadyImported"), rows.Count(row => row.Status == "Rejected"), rows.Sum(row => row.ImportedMessageCount), rows.Count(row => row.UnknownRequester), rows.Count(row => row.HistoricalSlaStatus == "Unknown"), operation, rows);
    }

    private static Guid StableGuid(string value)
    {
        var bytes = SHA256.HashData(Encoding.UTF8.GetBytes(value));
        bytes[6] = (byte)((bytes[6] & 0x0f) | 0x50);
        bytes[8] = (byte)((bytes[8] & 0x3f) | 0x80);
        return new Guid(bytes[..16]);
    }

    private static string Hash(string value) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(value))).ToLowerInvariant();
    private static void Add(NpgsqlCommand command, params object?[] values) { foreach (var value in values) command.Parameters.AddWithValue(value ?? DBNull.Value); }
    private static async Task SetTenantAsync(NpgsqlConnection connection, NpgsqlTransaction transaction, TenantId tenantId, CancellationToken ct) { await using var command = new NpgsqlCommand("select set_config('app.tenant_id',$1,true)", connection, transaction); command.Parameters.AddWithValue(tenantId.Value.ToString("D")); await command.ExecuteNonQueryAsync(ct); }

    private sealed record ImportBatchHeader(Guid Id, Guid LegalEntityId, string SourceSystem, string BatchReference, string FileSha256, string Status);
    private sealed record StagedRow(Guid Id, string RowReference, string ExternalCaseId, string Payload, string PayloadHash, string Status);
}
