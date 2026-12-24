using System.Security.Cryptography;
using System.Text.Json;
using Npgsql;
using Shared.Contracts.Platform;
using Shared.Primitives.Identifiers;

namespace Core.Services;

public sealed class NpgsqlGeneratedTenantExportFileStore(
    NpgsqlDataSource dataSource,
    S3PlatformFileStorage storage,
    TimeProvider clock) : IPlatformGeneratedTenantExportFileStore
{
    public const long MaximumExportBytes = 256L * 1024 * 1024;

    public async Task<GeneratedTenantExportFile> StoreAsync(TenantId tenantId, Guid actorId, Guid exportId, Guid leaseToken,
        string fileName, Stream content, IReadOnlyList<TenantExportDatasetResult> coverage, CancellationToken cancellationToken = default)
    {
        if (actorId == Guid.Empty || exportId == Guid.Empty || leaseToken == Guid.Empty || !content.CanRead || !content.CanSeek || content.Length is < 1 or > MaximumExportBytes
            || string.IsNullOrWhiteSpace(fileName) || fileName.Length > 160 || Path.GetFileName(fileName) != fileName)
            throw new ArgumentException("platform.tenant_export_file_invalid");
        // Every lease generation owns a distinct private file. A reclaimed attempt must
        // never reuse a previous attempt's object key or immutable file record.
        var fileId = leaseToken;
        var objectKey = $"tenant/{tenantId.Value:D}/platform/tenant_export/{exportId:D}/{fileId:D}";
        content.Position = 0;
        var hash = Convert.ToHexStringLower(await SHA256.HashDataAsync(content, cancellationToken));
        content.Position = 0;
        var uploaded = false;
        var commitStarted = false;
        try
        {
            await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
            await using var transaction = await connection.BeginTransactionAsync(cancellationToken);
            await SetTenantAsync(connection, transaction, tenantId, cancellationToken);

            // Check the live claim while holding its row lock. The file ID is fenced by
            // the lease generation even if the final job publication later loses the claim.
            await using (var claim = new NpgsqlCommand("select id from platform.tenant_data_export_job where tenant_id=$1 and id=$2 and status='Running' and lease_token=$3 and lease_until>now() for update", connection, transaction))
            {
                claim.Parameters.AddWithValue(tenantId.Value);
                claim.Parameters.AddWithValue(exportId);
                claim.Parameters.AddWithValue(leaseToken);
                if (await claim.ExecuteScalarAsync(cancellationToken) is null)
                    throw new InvalidOperationException("platform.tenant_export_lease_lost");
            }

            // Serialize retries within this specific lease generation.
            await using (var fileLock = new NpgsqlCommand("select pg_advisory_xact_lock(hashtextextended($1,0))", connection, transaction))
            {
                fileLock.Parameters.AddWithValue(fileId.ToString("D"));
                await fileLock.ExecuteNonQueryAsync(cancellationToken);
            }
            await using (var existing = new NpgsqlCommand("select tenant_id,owner_entity_type,owner_entity_id,object_key,size,sha256,status,classification from platform.file_record where id=$1", connection, transaction))
            {
                existing.Parameters.AddWithValue(fileId);
                await using var reader = await existing.ExecuteReaderAsync(cancellationToken);
                if (await reader.ReadAsync(cancellationToken))
                {
                    var valid = reader.GetGuid(0) == tenantId.Value && reader.GetString(1) == "tenant_export"
                        && reader.GetGuid(2) == exportId && reader.GetString(3) == objectKey
                        && reader.GetInt64(4) == content.Length && reader.GetString(5) == hash
                        && reader.GetString(6) == "Ready" && reader.GetString(7) == "confidential";
                    if (!valid) throw new InvalidOperationException("platform.tenant_export_file_conflict");
                    await reader.DisposeAsync();
                    await PublishAsync(connection, transaction, tenantId, actorId, exportId, leaseToken, content.Length, hash, coverage, cancellationToken);
                    commitStarted = true;
                    await transaction.CommitAsync(cancellationToken);
                    return new(fileId, exportId, content.Length, hash, "application/zip", fileName);
                }
            }

            await storage.EnsurePrivateBucketAsync(cancellationToken);
            await storage.StoreReadyObjectStreamAsync(objectKey, "application/zip", content, cancellationToken);
            uploaded = true;
            var now = clock.GetUtcNow();
            await using (var command = new NpgsqlCommand("insert into platform.file_record(id,tenant_id,owner_module,owner_entity_type,owner_entity_id,object_key,upload_object_key,original_name,content_type,size,sha256,status,classification,created_by,created_at) values($1,$2,'platform','tenant_export',$3,$4,null,$5,'application/zip',$6,$7,'Ready','confidential',$8,$9) on conflict(id) do nothing", connection, transaction))
            {
                command.Parameters.AddWithValue(fileId); command.Parameters.AddWithValue(tenantId.Value); command.Parameters.AddWithValue(exportId);
                command.Parameters.AddWithValue(objectKey); command.Parameters.AddWithValue(fileName); command.Parameters.AddWithValue((long)content.Length);
                command.Parameters.AddWithValue(hash); command.Parameters.AddWithValue(actorId); command.Parameters.AddWithValue(now);
                await command.ExecuteNonQueryAsync(cancellationToken);
            }
            await using (var verify = new NpgsqlCommand("select tenant_id,owner_entity_type,owner_entity_id,sha256 from platform.file_record where id=$1", connection, transaction))
            {
                verify.Parameters.AddWithValue(fileId);
                await using var reader = await verify.ExecuteReaderAsync(cancellationToken);
                if (!await reader.ReadAsync(cancellationToken) || reader.GetGuid(0) != tenantId.Value || reader.GetString(1) != "tenant_export" || reader.GetGuid(2) != exportId || reader.GetString(3) != hash)
                    throw new InvalidOperationException("platform.tenant_export_file_conflict");
            }
            await using (var checkAudit = new NpgsqlCommand("select exists(select 1 from platform.audit_entry where tenant_id=$1 and entity_id=$2 and action='platform.tenant_export.file.created')", connection, transaction))
            {
                checkAudit.Parameters.AddWithValue(tenantId.Value); checkAudit.Parameters.AddWithValue(fileId);
                if (await checkAudit.ExecuteScalarAsync(cancellationToken) is not true)
                    await NpgsqlAuditWriter.WriteAsync(connection, transaction, new AuditEntry(Guid.CreateVersion7(), tenantId, null, null,
                        "Human", actorId, null, "platform", "platform.tenant_export.file.created", "file_record", fileId, null,
                        JsonSerializer.Serialize(new { exportId, size = content.Length, sha256 = hash }), null,
                        "platform-tenant-export", exportId, System.Diagnostics.Activity.Current?.TraceId.ToString(), now, null), cancellationToken);
            }
            await PublishAsync(connection, transaction, tenantId, actorId, exportId, leaseToken, content.Length, hash, coverage, cancellationToken);
            commitStarted = true;
            await transaction.CommitAsync(cancellationToken);
            return new(fileId, exportId, content.Length, hash, "application/zip", fileName);
        }
        catch
        {
            // A failed commit acknowledgment is ambiguous; never delete an object
            // that might already be referenced by a committed export.
            if (uploaded && !commitStarted)
                try { await storage.DeleteAsync(objectKey, CancellationToken.None); } catch (PlatformFileStorageUnavailableException) { }
            throw;
        }
    }

    private async Task PublishAsync(NpgsqlConnection connection, NpgsqlTransaction transaction, TenantId tenantId,
        Guid actorId, Guid exportId, Guid leaseToken, long fileSize, string hash, IReadOnlyList<TenantExportDatasetResult> coverage, CancellationToken cancellationToken)
    {
        var finalStatus = coverage.Any(item => item.Status is "Unavailable" or "Failed") ? "Partial" : "Completed";
        var coverageJson = JsonSerializer.Serialize(coverage, new JsonSerializerOptions(JsonSerializerDefaults.Web));
        await using var update = new NpgsqlCommand("update platform.tenant_data_export_job set status=$3,completed_at=now(),lease_until=null,lease_token=null,file_id=$4,file_size=$5,sha256=$6,coverage=$7::jsonb where tenant_id=$1 and id=$2 and status='Running' and lease_token=$4", connection, transaction);
        update.Parameters.AddWithValue(tenantId.Value); update.Parameters.AddWithValue(exportId); update.Parameters.AddWithValue(finalStatus);
        update.Parameters.AddWithValue(leaseToken); update.Parameters.AddWithValue(fileSize); update.Parameters.AddWithValue(hash); update.Parameters.AddWithValue(coverageJson);
        if (await update.ExecuteNonQueryAsync(cancellationToken) != 1)
            throw new InvalidOperationException("platform.tenant_export_lease_lost");
        await NpgsqlAuditWriter.WriteAsync(connection, transaction, new AuditEntry(Guid.CreateVersion7(), tenantId, null, null, "Human", actorId, null,
            "platform", finalStatus == "Completed" ? "platform.tenant_export.completed" : "platform.tenant_export.partial", "tenant_data_export_job", exportId,
            null, JsonSerializer.Serialize(new { FileId = leaseToken, SizeBytes = fileSize, Sha256 = hash, datasets = coverage }), null,
            "platform-tenant-export", exportId, System.Diagnostics.Activity.Current?.TraceId.ToString(), clock.GetUtcNow(), null), cancellationToken);
    }

    public async Task<Stream?> ReadAsync(TenantId tenantId, Guid exportId, Guid fileId, CancellationToken cancellationToken = default)
    {
        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        await using var transaction = await connection.BeginTransactionAsync(cancellationToken);
        await SetTenantAsync(connection, transaction, tenantId, cancellationToken);
        string? objectKey = null;
        long size = 0;
        string? hash = null;
        await using (var command = new NpgsqlCommand("select object_key,size,sha256 from platform.file_record where tenant_id=$1 and id=$2 and owner_module='platform' and owner_entity_type='tenant_export' and owner_entity_id=$3 and status='Ready' and classification='confidential'", connection, transaction))
        {
            command.Parameters.AddWithValue(tenantId.Value); command.Parameters.AddWithValue(fileId); command.Parameters.AddWithValue(exportId);
            await using var reader = await command.ExecuteReaderAsync(cancellationToken);
            if (await reader.ReadAsync(cancellationToken)) { objectKey = reader.GetString(0); size = reader.GetInt64(1); hash = reader.GetString(2); }
        }
        await transaction.CommitAsync(cancellationToken);
        var prefix = $"tenant/{tenantId.Value:D}/platform/tenant_export/{exportId:D}";
        if (objectKey is null || size is < 1 or > MaximumExportBytes ||
            (!objectKey.StartsWith(prefix + "/", StringComparison.Ordinal) && !(fileId == exportId && objectKey == prefix))) return null;
        var stored = new TenantExportSpool(MaximumExportBytes);
        try
        {
            if (!await storage.ReadReadyObjectAsync(objectKey, size, stored, cancellationToken))
            {
                await stored.DisposeAsync();
                return null;
            }
            stored.Position = 0;
            if (!string.Equals(Convert.ToHexStringLower(await SHA256.HashDataAsync(stored, cancellationToken)), hash, StringComparison.Ordinal))
            {
                await stored.DisposeAsync();
                return null;
            }
            stored.Position = 0;
            return stored;
        }
        catch
        {
            await stored.DisposeAsync();
            throw;
        }
    }

    private static async Task SetTenantAsync(NpgsqlConnection connection, NpgsqlTransaction transaction, TenantId tenantId, CancellationToken cancellationToken)
    {
        await using var scope = new NpgsqlCommand("select set_config('app.tenant_id',$1,true)", connection, transaction);
        scope.Parameters.AddWithValue(tenantId.Value.ToString("D"));
        await scope.ExecuteNonQueryAsync(cancellationToken);
    }
}
