using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Core.Services;
using Microsoft.Extensions.Logging;
using Npgsql;
using Shared.Primitives.Identifiers;

namespace Core.IndustryProfiles;

public sealed record ConfirmIndustryProfileRequest(string ProfileId, string PreviewFingerprint, string IdempotencyKey, JsonElement Configuration, string Mode = "Apply");
public sealed record IndustryProfileOperationResult(Guid OperationId, string ProfileId, string State, string? OwnerReference, string? OwnerState, long? OwnerVersion, long LeaseEpoch, int AttemptCount);

public sealed class IndustryProfileOperationException(string code, int statusCode) : Exception(code)
{
    public string Code { get; } = code;
    public int StatusCode { get; } = statusCode;
}

public sealed class NpgsqlIndustryProfileApplication(
    NpgsqlDataSource dataSource,
    NpgsqlIndustryProfileQueries profiles,
    IEnumerable<IIndustryProfileOwnerSetup> ownerSetups,
    IAuditWriter auditWriter,
    ILogger<NpgsqlIndustryProfileApplication> logger)
{
    private static readonly Action<ILogger, Guid, Exception?> OwnerStepFailed = LoggerMessage.Define<Guid>(
        LogLevel.Error,
        new EventId(1, nameof(OwnerStepFailed)),
        "Industry profile owner step failed; operation {OperationId} remains recoverable.");

    private readonly Dictionary<string, IIndustryProfileOwnerSetup> owners = ownerSetups.ToDictionary(owner => owner.ProfileId, StringComparer.Ordinal);

    public async Task<IndustryProfileOperationResult> ConfirmAsync(TenantId tenant, Guid legalEntityId, Guid actorId, Guid membershipId, ConfirmIndustryProfileRequest request, CancellationToken ct)
    {
        if (request.Configuration.ValueKind != JsonValueKind.Object) throw new IndustryProfileOperationException("industry.configuration_invalid", 400);
        var profile = IndustryProfileCatalog.Find(request.ProfileId);
        if (request.Mode is not ("Apply" or "Upgrade" or "RemoveSelection")) throw new IndustryProfileOperationException("industry.operation_mode_invalid", 400);
        if (request.Mode != "RemoveSelection" && !owners.ContainsKey(profile.Id)) throw new IndustryProfileOperationException("industry.owner_unavailable", 409);
        var key = NormalizeKey(request.IdempotencyKey);
        var payloadHash = HashPayload(profile, request.Mode, request.PreviewFingerprint, request.Configuration);
        var existing = await FindByKeyAsync(tenant, legalEntityId, key, ct);
        if (existing is not null)
        {
            if (!CryptographicOperations.FixedTimeEquals(Convert.FromHexString(existing.PayloadHash), Convert.FromHexString(payloadHash)))
                throw new IndustryProfileOperationException("industry.idempotency_conflict", 409);
            return await ResumeCoreAsync(tenant, legalEntityId, actorId, membershipId, existing.OperationId, request, ct);
        }

        var preview = await ValidatePreviewAsync(tenant, legalEntityId, profile.Id, request.PreviewFingerprint, ct);
        var selectionVersion = await ReadSelectionVersionAsync(tenant, legalEntityId, profile.Id, ct);
        if ((request.Mode == "Apply" && selectionVersion is not null)
            || (request.Mode is "Upgrade" or "RemoveSelection" && selectionVersion is null))
            throw new IndustryProfileOperationException("industry.selection_state_conflict", 409);

        var operationId = Guid.CreateVersion7();
        try
        {
            await CreateOperationAsync(tenant, legalEntityId, actorId, operationId, profile, key, payloadHash, preview, request.Configuration, request.Mode, selectionVersion, ct);
        }
        catch (PostgresException exception) when (exception.SqlState == PostgresErrorCodes.UniqueViolation)
        {
            var raced = await FindByKeyAsync(tenant, legalEntityId, key, ct);
            if (raced is not null)
            {
                if (!CryptographicOperations.FixedTimeEquals(Convert.FromHexString(raced.PayloadHash), Convert.FromHexString(payloadHash)))
                    throw new IndustryProfileOperationException("industry.idempotency_conflict", 409);
                return await ResumeCoreAsync(tenant, legalEntityId, actorId, membershipId, raced.OperationId, request, ct);
            }
            throw new IndustryProfileOperationException("industry.operation_in_progress", 409);
        }

        return await ResumeCoreAsync(tenant, legalEntityId, actorId, membershipId, operationId, request, ct);
    }

    public async Task<IndustryProfileOperationResult> ResumeAsync(TenantId tenant, Guid legalEntityId, Guid actorId, Guid membershipId, Guid operationId, ConfirmIndustryProfileRequest? originalRequest, CancellationToken ct)
    {
        var operation = await ReadOperationAsync(tenant, legalEntityId, operationId, ct)
            ?? throw new KeyNotFoundException("industry.operation_not_found");
        if (operation.Mode != "RemoveSelection" && !owners.ContainsKey(operation.ProfileId)) throw new IndustryProfileOperationException("industry.owner_unavailable", 409);
        return await ResumeCoreAsync(tenant, legalEntityId, actorId, membershipId, operationId, originalRequest ?? new ConfirmIndustryProfileRequest(
            operation.ProfileId, operation.ExpectedFingerprint, operation.RequestKey, operation.Configuration, operation.Mode), ct);
    }

    public async Task<IndustryProfileOperationResult> GetAsync(TenantId tenant, Guid legalEntityId, Guid operationId, CancellationToken ct)
    {
        var operation = await ReadOperationAsync(tenant, legalEntityId, operationId, ct)
            ?? throw new KeyNotFoundException("industry.operation_not_found");
        if (!(await profiles.AvailableAsync(tenant, ct)).Any(profile => profile.Id == operation.ProfileId))
            throw new KeyNotFoundException("industry.operation_not_found");
        return operation.ToResult();
    }

    private async Task<IndustryProfileOperationResult> ResumeCoreAsync(TenantId tenant, Guid legalEntityId, Guid actorId, Guid membershipId, Guid operationId, ConfirmIndustryProfileRequest request, CancellationToken ct)
    {
        var operation = await ReadOperationAsync(tenant, legalEntityId, operationId, ct)
            ?? throw new KeyNotFoundException("industry.operation_not_found");
        if (operation.State == "Succeeded") return operation.ToResult();
        if (operation.State is "FailedPermanent" or "CancelledBeforeEffect") return operation.ToResult();
        try { await ValidatePreviewAsync(tenant, legalEntityId, operation.ProfileId, operation.ExpectedFingerprint, ct); }
        catch (IndustryProfileOperationException exception) when (operation.State == "Confirmed")
        {
            await CancelBeforeEffectAsync(tenant, legalEntityId, operationId, exception.Code, ct);
            throw;
        }
        var claimedEpoch = await ClaimAsync(tenant, legalEntityId, operationId, ct);
        if (claimedEpoch is null)
        {
            var current = await ReadOperationAsync(tenant, legalEntityId, operationId, ct);
            return current?.ToResult() ?? throw new KeyNotFoundException("industry.operation_not_found");
        }

        IndustryProfileOwnerSetupResult? ownerResult = null;
        try
        {
            if (operation.Mode != "RemoveSelection")
            {
                var owner = owners[operation.ProfileId];
                ownerResult = await owner.FindAsync(tenant, legalEntityId, operationId, ct);
                ownerResult ??= await owner.ApplyAsync(new IndustryProfileOwnerSetupRequest(
                    tenant, legalEntityId, operationId, actorId, operation.RequestKey, operation.PayloadHash, request.Configuration), ct);
            }
        }
        catch (IndustryProfileOwnerSetupFailureException exception) when (!exception.Retryable)
        {
            await MarkPermanentFailureAsync(tenant, legalEntityId, operationId, claimedEpoch.Value, exception.Code, ct);
            throw new IndustryProfileOperationException(exception.Code, 409);
        }
        catch (Exception exception)
        {
            await MarkUnknownAsync(tenant, legalEntityId, operationId, claimedEpoch.Value, ct);
            OwnerStepFailed(logger, operationId, exception);
            throw new IndustryProfileOperationException("industry.operation_result_pending", 202);
        }

        IndustryProfilePreview? finalPreview = null;
        try { finalPreview = await profiles.PreviewAsync(tenant, legalEntityId, operation.ProfileId, ct); }
        catch (KeyNotFoundException) { }
        var authorityStillValid = finalPreview is { CanConfirm: true }
            && finalPreview.EntitlementVersion == operation.ExpectedEntitlementVersion
            && finalPreview.RegistryFingerprint == operation.ExpectedRegistryDigest;
        var finalState = authorityStillValid ? "Succeeded" : "Partial";
        var selectionState = operation.Mode == "RemoveSelection" && authorityStillValid ? "Removed" : authorityStillValid ? "Selected" : "NeedsAttention";
        var saved = await FinalizeAsync(tenant, legalEntityId, actorId, membershipId, operation, ownerResult, claimedEpoch.Value, finalState, selectionState, ct);
        if (!saved) return await ReadOperationAsync(tenant, legalEntityId, operationId, ct) is { } fenced ? fenced.ToResult() : throw new KeyNotFoundException("industry.operation_not_found");
        return await ReadOperationAsync(tenant, legalEntityId, operationId, ct) is { } result ? result.ToResult(ownerResult) : throw new KeyNotFoundException("industry.operation_not_found");
    }

    private async Task<IndustryProfilePreview> ValidatePreviewAsync(TenantId tenant, Guid legalEntityId, string profileId, string expectedFingerprint, CancellationToken ct)
    {
        IndustryProfilePreview preview;
        try { preview = await profiles.PreviewAsync(tenant, legalEntityId, profileId, ct); }
        catch (KeyNotFoundException) { throw new IndustryProfileOperationException("industry.profile_unavailable", 404); }
        if (!CryptographicOperations.FixedTimeEquals(Encoding.UTF8.GetBytes(preview.Fingerprint), Encoding.UTF8.GetBytes(expectedFingerprint)))
            throw new IndustryProfileOperationException("industry.preview_stale", 409);
        if (!preview.CanConfirm) throw new IndustryProfileOperationException("industry.prerequisites_unavailable", 409);
        return preview;
    }

    private async Task CreateOperationAsync(TenantId tenant, Guid entityId, Guid actorId, Guid operationId, IndustryProfileDefinition profile, string key, string payloadHash, IndustryProfilePreview preview, JsonElement configuration, string mode, long? selectionVersion, CancellationToken ct)
    {
        await using var connection = await dataSource.OpenConnectionAsync(ct);
        await using var transaction = await connection.BeginTransactionAsync(ct);
        await NpgsqlIndustryProfileQueries.SetTenantAsync(connection, transaction, tenant, ct);
        await NpgsqlIndustryProfileQueries.EnsureEntityAsync(connection, transaction, tenant, entityId, ct);
        const string insert = "insert into platform.industry_profile_apply(tenant_id,legal_entity_id,operation_id,profile_id,profile_version,definition_digest,mode,base_selection_version,expected_entitlement_version,expected_registry_digest,request_key,payload_hash,confirmed_by,state,lease_epoch,attempt_count,expected_preview_fingerprint,request_json) values($1,$2,$3,$4,$5,$6,$7,$8,$9,$10,$11,$12,$13,'Confirmed',0,0,$14,$15::jsonb)";
        await using (var command = new NpgsqlCommand(insert, connection, transaction))
        {
            command.Parameters.AddWithValue(tenant.Value); command.Parameters.AddWithValue(entityId); command.Parameters.AddWithValue(operationId); command.Parameters.AddWithValue(profile.Id); command.Parameters.AddWithValue(profile.Version); command.Parameters.AddWithValue(DefinitionDigest(profile));
            command.Parameters.AddWithValue(mode); command.Parameters.AddWithValue((object?)selectionVersion ?? DBNull.Value); command.Parameters.AddWithValue(preview.EntitlementVersion ?? 0L); command.Parameters.AddWithValue(preview.RegistryFingerprint); command.Parameters.AddWithValue(key); command.Parameters.AddWithValue(payloadHash); command.Parameters.AddWithValue(actorId); command.Parameters.AddWithValue(preview.Fingerprint); command.Parameters.AddWithValue(configuration.GetRawText());
            await command.ExecuteNonQueryAsync(ct);
        }
        await using (var step = new NpgsqlCommand("insert into platform.industry_profile_apply_step(tenant_id,legal_entity_id,operation_id,step_code,ordinal,owner_module_id,status) values($1,$2,$3,'owner-setup',0,$4,'Pending')", connection, transaction))
        {
            step.Parameters.AddWithValue(tenant.Value); step.Parameters.AddWithValue(entityId); step.Parameters.AddWithValue(operationId); step.Parameters.AddWithValue(profile.RequiredModuleId);
            await step.ExecuteNonQueryAsync(ct);
        }
        await transaction.CommitAsync(ct);
    }

    private async Task<long?> ClaimAsync(TenantId tenant, Guid entityId, Guid operationId, CancellationToken ct)
    {
        await using var connection = await dataSource.OpenConnectionAsync(ct);
        await using var transaction = await connection.BeginTransactionAsync(ct);
        await NpgsqlIndustryProfileQueries.SetTenantAsync(connection, transaction, tenant, ct);
        await using var command = new NpgsqlCommand("update platform.industry_profile_apply set state='Running',lease_epoch=lease_epoch+1,lease_until=clock_timestamp()+interval '5 minutes',attempt_count=attempt_count+1,updated_at=clock_timestamp() where tenant_id=$1 and legal_entity_id=$2 and operation_id=$3 and state in ('Confirmed','Running','Unknown','Partial','FailedRetryable') and (lease_until is null or lease_until < clock_timestamp()) returning lease_epoch", connection, transaction);
        command.Parameters.AddWithValue(tenant.Value); command.Parameters.AddWithValue(entityId); command.Parameters.AddWithValue(operationId);
        var result = await command.ExecuteScalarAsync(ct);
        await transaction.CommitAsync(ct);
        return result is long epoch ? epoch : null;
    }

    private async Task MarkUnknownAsync(TenantId tenant, Guid entityId, Guid operationId, long epoch, CancellationToken ct)
    {
        await using var connection = await dataSource.OpenConnectionAsync(ct);
        await using var transaction = await connection.BeginTransactionAsync(ct);
        await NpgsqlIndustryProfileQueries.SetTenantAsync(connection, transaction, tenant, ct);
        await using var command = new NpgsqlCommand("update platform.industry_profile_apply set state='Unknown',lease_until=null,updated_at=clock_timestamp() where tenant_id=$1 and legal_entity_id=$2 and operation_id=$3 and state='Running' and lease_epoch=$4", connection, transaction);
        command.Parameters.AddWithValue(tenant.Value); command.Parameters.AddWithValue(entityId); command.Parameters.AddWithValue(operationId); command.Parameters.AddWithValue(epoch);
        await command.ExecuteNonQueryAsync(ct);
        await transaction.CommitAsync(ct);
    }

    private async Task CancelBeforeEffectAsync(TenantId tenant, Guid entityId, Guid operationId, string code, CancellationToken ct)
    {
        await using var connection = await dataSource.OpenConnectionAsync(ct);
        await using var transaction = await connection.BeginTransactionAsync(ct);
        await NpgsqlIndustryProfileQueries.SetTenantAsync(connection, transaction, tenant, ct);
        await using var command = new NpgsqlCommand("update platform.industry_profile_apply set state='CancelledBeforeEffect',last_failure_code=$4,lease_until=null,updated_at=clock_timestamp() where tenant_id=$1 and legal_entity_id=$2 and operation_id=$3 and state='Confirmed'", connection, transaction);
        command.Parameters.AddWithValue(tenant.Value); command.Parameters.AddWithValue(entityId); command.Parameters.AddWithValue(operationId); command.Parameters.AddWithValue(code);
        await command.ExecuteNonQueryAsync(ct);
        await using var step = new NpgsqlCommand("update platform.industry_profile_apply_step set status='Skipped',updated_at=clock_timestamp() where tenant_id=$1 and legal_entity_id=$2 and operation_id=$3 and status='Pending'", connection, transaction);
        step.Parameters.AddWithValue(tenant.Value); step.Parameters.AddWithValue(entityId); step.Parameters.AddWithValue(operationId);
        await step.ExecuteNonQueryAsync(ct);
        await transaction.CommitAsync(ct);
    }

    private async Task MarkPermanentFailureAsync(TenantId tenant, Guid entityId, Guid operationId, long epoch, string code, CancellationToken ct)
    {
        await using var connection = await dataSource.OpenConnectionAsync(ct);
        await using var transaction = await connection.BeginTransactionAsync(ct);
        await NpgsqlIndustryProfileQueries.SetTenantAsync(connection, transaction, tenant, ct);
        await using var command = new NpgsqlCommand("update platform.industry_profile_apply set state='FailedPermanent',last_failure_code=$5,lease_until=null,updated_at=clock_timestamp() where tenant_id=$1 and legal_entity_id=$2 and operation_id=$3 and lease_epoch=$4 and state='Running'", connection, transaction);
        command.Parameters.AddWithValue(tenant.Value); command.Parameters.AddWithValue(entityId); command.Parameters.AddWithValue(operationId); command.Parameters.AddWithValue(epoch); command.Parameters.AddWithValue(code);
        if (await command.ExecuteNonQueryAsync(ct) == 1)
        {
            await using var step = new NpgsqlCommand("update platform.industry_profile_apply_step set status='FailedPermanent',safe_error_ref=$5,lease_until=null,updated_at=clock_timestamp() where tenant_id=$1 and legal_entity_id=$2 and operation_id=$3 and step_code='owner-setup' and ordinal=0 and lease_epoch=$4", connection, transaction);
            step.Parameters.AddWithValue(tenant.Value); step.Parameters.AddWithValue(entityId); step.Parameters.AddWithValue(operationId); step.Parameters.AddWithValue(epoch); step.Parameters.AddWithValue(code);
            await step.ExecuteNonQueryAsync(ct);
        }
        await transaction.CommitAsync(ct);
    }

    private async Task<bool> FinalizeAsync(TenantId tenant, Guid entityId, Guid actorId, Guid membershipId, StoredOperation operation, IndustryProfileOwnerSetupResult? ownerResult, long epoch, string state, string selectionState, CancellationToken ct)
    {
        await using var connection = await dataSource.OpenConnectionAsync(ct);
        await using var transaction = await connection.BeginTransactionAsync(ct);
        await NpgsqlIndustryProfileQueries.SetTenantAsync(connection, transaction, tenant, ct);
        await using (var command = new NpgsqlCommand("update platform.industry_profile_apply set state=$5,lease_until=null,updated_at=clock_timestamp() where tenant_id=$1 and legal_entity_id=$2 and operation_id=$3 and lease_epoch=$4 and state='Running' and lease_until>clock_timestamp()", connection, transaction))
        {
            command.Parameters.AddWithValue(tenant.Value); command.Parameters.AddWithValue(entityId); command.Parameters.AddWithValue(operation.OperationId); command.Parameters.AddWithValue(epoch); command.Parameters.AddWithValue(state);
            if (await command.ExecuteNonQueryAsync(ct) != 1) { await transaction.RollbackAsync(ct); return false; }
        }
        await using (var step = new NpgsqlCommand("update platform.industry_profile_apply_step set owner_operation_ref=$5,expected_owner_version=$6,status=$8,attempts=attempts+1,lease_epoch=$7,lease_until=null,updated_at=clock_timestamp() where tenant_id=$1 and legal_entity_id=$2 and operation_id=$3 and step_code='owner-setup' and ordinal=0", connection, transaction))
        {
            step.Parameters.AddWithValue(tenant.Value); step.Parameters.AddWithValue(entityId); step.Parameters.AddWithValue(operation.OperationId); step.Parameters.AddWithValue(operation.ProfileId); step.Parameters.AddWithValue((object?)ownerResult?.OwnerReference ?? DBNull.Value); step.Parameters.AddWithValue((object?)ownerResult?.Version.ToString(System.Globalization.CultureInfo.InvariantCulture) ?? DBNull.Value); step.Parameters.AddWithValue(epoch); step.Parameters.AddWithValue(operation.Mode == "RemoveSelection" ? "Skipped" : "Succeeded");
            await step.ExecuteNonQueryAsync(ct);
        }
        await using (var selection = new NpgsqlCommand(operation.Mode == "RemoveSelection"
            ? "update platform.industry_profile_selection set selection_state='Removed',version=version+1,changed_by=$3,updated_at=clock_timestamp(),removed_at=clock_timestamp() where tenant_id=$1 and legal_entity_id=$2 and profile_id=$4 and selection_state<>'Removed'"
            : "insert into platform.industry_profile_selection(tenant_id,legal_entity_id,profile_id,selected_version,definition_digest,selection_state,version,created_by,changed_by) values($1,$2,$4,$5,$6,$7,1,$3,$3) on conflict(tenant_id,legal_entity_id,profile_id) do update set selected_version=excluded.selected_version,definition_digest=excluded.definition_digest,selection_state=excluded.selection_state,version=platform.industry_profile_selection.version+1,changed_by=excluded.changed_by,updated_at=clock_timestamp(),removed_at=null", connection, transaction))
        {
            selection.Parameters.AddWithValue(tenant.Value); selection.Parameters.AddWithValue(entityId); selection.Parameters.AddWithValue(actorId); selection.Parameters.AddWithValue(operation.ProfileId); selection.Parameters.AddWithValue(operation.ProfileVersion); selection.Parameters.AddWithValue(operation.DefinitionDigest); selection.Parameters.AddWithValue(selectionState);
            if (await selection.ExecuteNonQueryAsync(ct) != 1) { await transaction.RollbackAsync(ct); return false; }
        }
        var audit = new AuditEntry(Guid.CreateVersion7(), tenant, entityId, null, "Human", actorId, membershipId, "platform-kernel", operation.Mode == "RemoveSelection" ? "industry_profile_selection_removed" : "industry_profile_applied", "industry_profile_apply", operation.OperationId, null,
            JsonSerializer.Serialize(new { operation.ProfileId, operation.ProfileVersion, operation.OperationId, operation.Mode, state, ownerReference = ownerResult?.OwnerReference, ownerState = ownerResult?.State, ownerVersion = ownerResult?.Version }), null, "api", operation.OperationId, System.Diagnostics.Activity.Current?.Id, DateTimeOffset.UtcNow, null);
        if (auditWriter is NpgsqlAuditWriter) await NpgsqlAuditWriter.WriteAsync(connection, transaction, audit, ct);
        else await auditWriter.WriteAsync(audit, ct);
        await transaction.CommitAsync(ct);
        return true;
    }

    private async Task<StoredOperation?> FindByKeyAsync(TenantId tenant, Guid entityId, string key, CancellationToken ct)
    {
        await using var connection = await dataSource.OpenConnectionAsync(ct);
        await using var transaction = await connection.BeginTransactionAsync(ct);
        await NpgsqlIndustryProfileQueries.SetTenantAsync(connection, transaction, tenant, ct);
        await using var command = new NpgsqlCommand(OperationSelect + " where tenant_id=$1 and legal_entity_id=$2 and request_key=$3", connection, transaction);
        command.Parameters.AddWithValue(tenant.Value); command.Parameters.AddWithValue(entityId); command.Parameters.AddWithValue(key);
        var result = await ReadAsync(command, ct);
        await transaction.CommitAsync(ct);
        return result;
    }

    private async Task<long?> ReadSelectionVersionAsync(TenantId tenant, Guid entityId, string profileId, CancellationToken ct)
    {
        await using var connection = await dataSource.OpenConnectionAsync(ct);
        await using var transaction = await connection.BeginTransactionAsync(ct);
        await NpgsqlIndustryProfileQueries.SetTenantAsync(connection, transaction, tenant, ct);
        await using var command = new NpgsqlCommand("select version from platform.industry_profile_selection where tenant_id=$1 and legal_entity_id=$2 and profile_id=$3 and selection_state<>'Removed'", connection, transaction);
        command.Parameters.AddWithValue(tenant.Value); command.Parameters.AddWithValue(entityId); command.Parameters.AddWithValue(profileId);
        var value = await command.ExecuteScalarAsync(ct);
        await transaction.CommitAsync(ct);
        return value is long version ? version : null;
    }

    private async Task<StoredOperation?> ReadOperationAsync(TenantId tenant, Guid entityId, Guid operationId, CancellationToken ct)
    {
        await using var connection = await dataSource.OpenConnectionAsync(ct);
        await using var transaction = await connection.BeginTransactionAsync(ct);
        await NpgsqlIndustryProfileQueries.SetTenantAsync(connection, transaction, tenant, ct);
        await using var command = new NpgsqlCommand(OperationSelect + " where tenant_id=$1 and legal_entity_id=$2 and operation_id=$3", connection, transaction);
        command.Parameters.AddWithValue(tenant.Value); command.Parameters.AddWithValue(entityId); command.Parameters.AddWithValue(operationId);
        var result = await ReadAsync(command, ct);
        await transaction.CommitAsync(ct);
        return result;
    }

    private const string OperationSelect = "select operation_id,profile_id,mode,profile_version,definition_digest,request_key,payload_hash,expected_registry_digest,expected_entitlement_version,state,lease_epoch,attempt_count,expected_preview_fingerprint,request_json::text from platform.industry_profile_apply";

    private static async Task<StoredOperation?> ReadAsync(NpgsqlCommand command, CancellationToken ct)
    {
        await using var reader = await command.ExecuteReaderAsync(ct);
        if (!await reader.ReadAsync(ct)) return null;
        var fingerprint = reader.GetString(12);
        var configuration = JsonDocument.Parse(reader.GetString(13)).RootElement.Clone();
        return new(reader.GetGuid(0), reader.GetString(1), reader.GetString(2), reader.GetString(3), reader.GetString(4), reader.GetString(5), reader.GetString(6), reader.GetString(7), reader.GetInt64(8), reader.GetString(9), reader.GetInt64(10), reader.GetInt32(11), fingerprint, configuration);
    }

    private static string NormalizeKey(string value)
    {
        var normalized = value?.Trim();
        if (string.IsNullOrWhiteSpace(normalized) || normalized.Length > 128) throw new IndustryProfileOperationException("industry.idempotency_key_invalid", 400);
        return normalized;
    }

    private static string HashPayload(IndustryProfileDefinition profile, string mode, string fingerprint, JsonElement configuration)
    {
        using var stream = new MemoryStream();
        using (var writer = new Utf8JsonWriter(stream))
        {
            writer.WriteStartObject(); writer.WriteString("profileId", profile.Id); writer.WriteString("profileVersion", profile.Version); writer.WriteString("mode", mode); writer.WriteString("previewFingerprint", fingerprint); writer.WritePropertyName("configuration"); WriteCanonical(writer, configuration); writer.WriteEndObject();
        }
        return Convert.ToHexString(SHA256.HashData(stream.ToArray())).ToLowerInvariant();
    }

    private static string DefinitionDigest(IndustryProfileDefinition profile)
        => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes($"{profile.Id}|{profile.Version}|{profile.RequiredModuleId}"))).ToLowerInvariant();

    private static void WriteCanonical(Utf8JsonWriter writer, JsonElement value)
    {
        switch (value.ValueKind)
        {
            case JsonValueKind.Object:
                writer.WriteStartObject(); foreach (var property in value.EnumerateObject().OrderBy(item => item.Name, StringComparer.Ordinal)) { writer.WritePropertyName(property.Name); WriteCanonical(writer, property.Value); } writer.WriteEndObject(); break;
            case JsonValueKind.Array:
                writer.WriteStartArray(); foreach (var item in value.EnumerateArray()) WriteCanonical(writer, item); writer.WriteEndArray(); break;
            default: value.WriteTo(writer); break;
        }
    }

    private sealed record StoredOperation(Guid OperationId, string ProfileId, string Mode, string ProfileVersion, string DefinitionDigest, string RequestKey, string PayloadHash, string ExpectedRegistryDigest, long ExpectedEntitlementVersion, string State, long LeaseEpoch, int AttemptCount, string ExpectedFingerprint, JsonElement Configuration)
    {
        public IndustryProfileOperationResult ToResult(IndustryProfileOwnerSetupResult? owner = null) => new(OperationId, ProfileId, State, owner?.OwnerReference, owner?.State, owner?.Version, LeaseEpoch, AttemptCount);
    }
}
