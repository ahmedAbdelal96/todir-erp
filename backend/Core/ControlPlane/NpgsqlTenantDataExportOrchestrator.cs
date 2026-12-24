using System.IO.Compression;
using System.Security.Cryptography;
using System.Text.Json;
using Core.Modules;
using Core.Services;
using Npgsql;
using Shared.Contracts.Platform;
using Shared.Primitives.Identifiers;

namespace Core.ControlPlane;

public sealed class NpgsqlTenantDataExportOrchestrator(
    NpgsqlDataSource dataSource,
    IPlatformGeneratedTenantExportFileStore files,
    IEnumerable<ITenantExportDatasetContribution> contributions,
    IEnumerable<IModuleManifestProvider> modules,
    TimeProvider clock) : ITenantDataExportOrchestrator
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);
    private static readonly string RequestHash = Convert.ToHexStringLower(SHA256.HashData("tenant-export-v1"u8));

    public async Task<TenantDataExportJob> RequestAsync(TenantId tenantId, Guid requesterId, string idempotencyKey, CancellationToken cancellationToken = default)
    {
        if (requesterId == Guid.Empty || string.IsNullOrWhiteSpace(idempotencyKey) || idempotencyKey.Trim().Length is < 8 or > 160)
            throw new TenantDataExportException("platform.tenant_export_request_invalid");

        TenantDataExportJob job;
        await using (var connection = await dataSource.OpenConnectionAsync(cancellationToken))
        await using (var transaction = await connection.BeginTransactionAsync(cancellationToken))
        {
            await SetTenantAsync(connection, transaction, tenantId, cancellationToken);
            var inserted = false;
            await using (var insert = new NpgsqlCommand("insert into platform.tenant_data_export_job(id,tenant_id,requested_by,idempotency_key,request_sha256,status) values($1,$2,$3,$4,$5,'Requested') on conflict(tenant_id,requested_by,idempotency_key) do nothing", connection, transaction))
            {
                insert.Parameters.AddWithValue(Guid.CreateVersion7()); insert.Parameters.AddWithValue(tenantId.Value); insert.Parameters.AddWithValue(requesterId);
                insert.Parameters.AddWithValue(idempotencyKey.Trim()); insert.Parameters.AddWithValue(RequestHash);
                inserted = await insert.ExecuteNonQueryAsync(cancellationToken) == 1;
            }
            job = await LoadByKeyAsync(connection, transaction, tenantId, requesterId, idempotencyKey.Trim(), cancellationToken)
                ?? throw new TenantDataExportException("platform.tenant_export_unavailable");
            if (!string.Equals(await ReadRequestHashAsync(connection, transaction, tenantId, job.Id, cancellationToken), RequestHash, StringComparison.Ordinal))
                throw new TenantDataExportException("platform.tenant_export_idempotency_conflict", true);
            if (job.Status == "Failed")
            {
                await using var retry = new NpgsqlCommand("update platform.tenant_data_export_job set status='Requested',completed_at=null,failure_code=null,coverage='[]'::jsonb where tenant_id=$1 and id=$2 and status='Failed' and attempt<3", connection, transaction);
                retry.Parameters.AddWithValue(tenantId.Value); retry.Parameters.AddWithValue(job.Id);
                if (await retry.ExecuteNonQueryAsync(cancellationToken) == 1)
                    job = await LoadByKeyAsync(connection, transaction, tenantId, requesterId, idempotencyKey.Trim(), cancellationToken) ?? job;
            }
            if (inserted)
                await NpgsqlAuditWriter.WriteAsync(connection, transaction, new AuditEntry(Guid.CreateVersion7(), tenantId, null, null, "Human", requesterId, null,
                    "platform", "platform.tenant_export.requested", "tenant_data_export_job", job.Id, null, null, null,
                    "platform-tenant-export", job.Id, System.Diagnostics.Activity.Current?.TraceId.ToString(), clock.GetUtcNow(), null), cancellationToken);
            await transaction.CommitAsync(cancellationToken);
        }

        if (job.Status is "Requested" or "Running") job = await RunAsync(tenantId, requesterId, job.Id, cancellationToken);
        return job;
    }

    public Task<TenantDataExportJob?> GetAsync(TenantId tenantId, Guid requesterId, Guid exportId, CancellationToken cancellationToken = default)
        => LoadAsync(tenantId, requesterId, exportId, cancellationToken);

    public async Task<IReadOnlyList<TenantDataExportJob>> ListAsync(TenantId tenantId, int limit = 10, CancellationToken cancellationToken = default)
    {
        var boundedLimit = Math.Clamp(limit, 1, 50);
        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        await using var transaction = await connection.BeginTransactionAsync(cancellationToken);
        await SetTenantAsync(connection, transaction, tenantId, cancellationToken);
        await using var command = new NpgsqlCommand("select id,requested_by,status,attempt,requested_at,completed_at,file_id,file_size,sha256,coverage,failure_code from platform.tenant_data_export_job where tenant_id=$1 order by requested_at desc, id desc limit $2", connection, transaction);
        command.Parameters.AddWithValue(tenantId.Value);
        command.Parameters.AddWithValue(boundedLimit);
        var items = new List<TenantDataExportJob>();
        await using (var reader = await command.ExecuteReaderAsync(cancellationToken))
            while (await reader.ReadAsync(cancellationToken)) items.Add(Read(reader, tenantId));
        await transaction.CommitAsync(cancellationToken);
        return items;
    }

    public async Task<Stream?> OpenDownloadAsync(TenantId tenantId, Guid requesterId, Guid exportId, CancellationToken cancellationToken = default)
    {
        var job = await LoadAsync(tenantId, requesterId, exportId, cancellationToken);
        if (job is not { Status: "Completed" or "Partial", FileId: not null }) return null;
        var content = await files.ReadAsync(tenantId, exportId, job.FileId.Value, cancellationToken);
        return content is null ? null : new MemoryStream(content, writable: false);
    }

    private async Task<TenantDataExportJob> RunAsync(TenantId tenantId, Guid requesterId, Guid exportId, CancellationToken cancellationToken)
    {
        var leaseToken = Guid.CreateVersion7();
        await using (var connection = await dataSource.OpenConnectionAsync(cancellationToken))
        await using (var transaction = await connection.BeginTransactionAsync(cancellationToken))
        {
            await SetTenantAsync(connection, transaction, tenantId, cancellationToken);
            await using var claim = new NpgsqlCommand("update platform.tenant_data_export_job set status='Running',attempt=attempt+1,lease_token=$3,lease_until=now()+interval '5 minutes',started_at=now(),failure_code=null where tenant_id=$1 and id=$2 and (status='Requested' or (status='Running' and lease_until<=now())) returning id", connection, transaction);
            claim.Parameters.AddWithValue(tenantId.Value); claim.Parameters.AddWithValue(exportId); claim.Parameters.AddWithValue(leaseToken);
            var claimed = await claim.ExecuteScalarAsync(cancellationToken) is not null;
            await transaction.CommitAsync(cancellationToken);
            if (!claimed) return await LoadAsync(tenantId, requesterId, exportId, cancellationToken) ?? throw new TenantDataExportException("platform.tenant_export_unavailable");
        }

        var asOf = clock.GetUtcNow();
        var results = new List<TenantExportDatasetResult>();
        byte[] archive;
        try
        {
            await using var output = new BoundedMemoryStream(NpgsqlGeneratedTenantExportFileStore.MaximumExportBytes);
            using (var zip = new ZipArchive(output, ZipArchiveMode.Create, leaveOpen: true))
            {
                var providers = contributions.OrderBy(item => item.OwnerModule, StringComparer.Ordinal).ThenBy(item => item.DatasetCode, StringComparer.Ordinal).ToArray();
                var registeredOwners = providers.Select(item => item.OwnerModule).ToHashSet(StringComparer.Ordinal);
                foreach (var provider in providers)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    var entry = zip.CreateEntry($"datasets/{provider.OwnerModule}/{provider.DatasetCode}.{provider.FileExtension}", CompressionLevel.Fastest);
                    try
                    {
                        await using var entryStream = entry.Open();
                        using var hashingStream = new HashingWriteStream(entryStream);
                        var count = await provider.WriteAsync(tenantId, hashingStream, cancellationToken);
                        results.Add(new(provider.DatasetCode, provider.OwnerModule, count, hashingStream.BytesWritten,
                            hashingStream.GetHash(), "Included"));
                    }
                    catch (OperationCanceledException) { throw; }
                    catch (Exception exception) when (exception is not OutOfMemoryException and not StackOverflowException)
                    {
                        results.Add(new(provider.DatasetCode, provider.OwnerModule, 0, 0, string.Empty, "Failed", SafeFailure(exception)));
                    }
                }

                foreach (var module in modules.Select(item => item.Manifest).Where(item => item.Id is not "platform-kernel" and not "platform").DistinctBy(item => item.Id, StringComparer.Ordinal).OrderBy(item => item.Id, StringComparer.Ordinal))
                    if (!registeredOwners.Contains(module.Id)) results.Add(new($"{module.Id}.unavailable", module.Id, 0, 0, string.Empty, "Unavailable", "export.owner_contract_unavailable"));

                var manifest = new
                {
                    tenantId = tenantId.Value,
                    generatedAt = asOf,
                    formatVersion = 1,
                    exportId,
                    status = results.Any(item => item.Status is "Unavailable" or "Failed") ? "Partial" : "Completed",
                    datasets = results.OrderBy(item => item.OwnerModule, StringComparer.Ordinal).ThenBy(item => item.DatasetCode, StringComparer.Ordinal)
                };
                var manifestEntry = zip.CreateEntry("manifest.json", CompressionLevel.Fastest);
                await using var manifestStream = manifestEntry.Open();
                await JsonSerializer.SerializeAsync(manifestStream, manifest, JsonOptions, cancellationToken);
            }
            archive = output.ToArray();
        }
        catch (Exception exception) when (exception is not OperationCanceledException and not OutOfMemoryException and not StackOverflowException)
        {
            await SetFailureAsync(tenantId, exportId, leaseToken, SafeFailure(exception), cancellationToken);
            return await LoadAsync(tenantId, requesterId, exportId, cancellationToken) ?? throw new TenantDataExportException("platform.tenant_export_unavailable");
        }

        GeneratedTenantExportFile storedFile;
        try { storedFile = await files.StoreAsync(tenantId, requesterId, exportId, leaseToken, $"customer-export-{exportId:N}.zip", archive, cancellationToken); }
        catch (InvalidOperationException exception) when (exception.Message == "platform.tenant_export_lease_lost")
        {
            return await LoadAsync(tenantId, requesterId, exportId, cancellationToken) ?? throw new TenantDataExportException("platform.tenant_export_unavailable");
        }
        catch (PlatformFileStorageUnavailableException)
        {
            await SetFailureAsync(tenantId, exportId, leaseToken, "export.file_storage_unavailable", cancellationToken);
            return await LoadAsync(tenantId, requesterId, exportId, cancellationToken) ?? throw new TenantDataExportException("platform.tenant_export_unavailable");
        }
        var finalStatus = results.Any(item => item.Status is "Unavailable" or "Failed") ? "Partial" : "Completed";
        var coverageJson = JsonSerializer.Serialize(results, JsonOptions);
        await using (var connection = await dataSource.OpenConnectionAsync(cancellationToken))
        await using (var transaction = await connection.BeginTransactionAsync(cancellationToken))
        {
            await SetTenantAsync(connection, transaction, tenantId, cancellationToken);
            await using var update = new NpgsqlCommand("update platform.tenant_data_export_job set status=$3,completed_at=now(),lease_until=null,lease_token=null,file_id=$4,file_size=$5,sha256=$6,coverage=$7::jsonb where tenant_id=$1 and id=$2 and status='Running' and lease_token=$8", connection, transaction);
            update.Parameters.AddWithValue(tenantId.Value); update.Parameters.AddWithValue(exportId); update.Parameters.AddWithValue(finalStatus);
            update.Parameters.AddWithValue(storedFile.FileId); update.Parameters.AddWithValue(storedFile.SizeBytes); update.Parameters.AddWithValue(storedFile.Sha256); update.Parameters.AddWithValue(coverageJson);
            update.Parameters.AddWithValue(leaseToken);
            if (await update.ExecuteNonQueryAsync(cancellationToken) != 1) throw new TenantDataExportException("platform.tenant_export_state_conflict", true);
            await NpgsqlAuditWriter.WriteAsync(connection, transaction, new AuditEntry(Guid.CreateVersion7(), tenantId, null, null, "Human", requesterId, null,
                "platform", finalStatus == "Completed" ? "platform.tenant_export.completed" : "platform.tenant_export.partial", "tenant_data_export_job", exportId,
                null, JsonSerializer.Serialize(new { storedFile.FileId, storedFile.SizeBytes, storedFile.Sha256, datasets = results }), null,
                "platform-tenant-export", exportId, System.Diagnostics.Activity.Current?.TraceId.ToString(), clock.GetUtcNow(), null), cancellationToken);
            await transaction.CommitAsync(cancellationToken);
        }
        return await LoadAsync(tenantId, requesterId, exportId, cancellationToken) ?? throw new TenantDataExportException("platform.tenant_export_unavailable");
    }

    private async Task<TenantDataExportJob?> LoadAsync(TenantId tenantId, Guid requesterId, Guid exportId, CancellationToken cancellationToken)
    {
        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        await using var transaction = await connection.BeginTransactionAsync(cancellationToken);
        await SetTenantAsync(connection, transaction, tenantId, cancellationToken);
        await using var command = new NpgsqlCommand("select id,requested_by,status,attempt,requested_at,completed_at,file_id,file_size,sha256,coverage,failure_code from platform.tenant_data_export_job where tenant_id=$1 and id=$2", connection, transaction);
        command.Parameters.AddWithValue(tenantId.Value); command.Parameters.AddWithValue(exportId);
        TenantDataExportJob? job = null;
        await using (var reader = await command.ExecuteReaderAsync(cancellationToken))
            if (await reader.ReadAsync(cancellationToken)) job = Read(reader, tenantId);
        await transaction.CommitAsync(cancellationToken);
        return job;
    }

    private static async Task<TenantDataExportJob?> LoadByKeyAsync(NpgsqlConnection connection, NpgsqlTransaction transaction, TenantId tenantId, Guid requesterId, string key, CancellationToken cancellationToken)
    {
        await using var command = new NpgsqlCommand("select id,requested_by,status,attempt,requested_at,completed_at,file_id,file_size,sha256,coverage,failure_code from platform.tenant_data_export_job where tenant_id=$1 and requested_by=$2 and idempotency_key=$3", connection, transaction);
        command.Parameters.AddWithValue(tenantId.Value); command.Parameters.AddWithValue(requesterId); command.Parameters.AddWithValue(key);
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        return await reader.ReadAsync(cancellationToken) ? Read(reader, tenantId) : null;
    }

    private static async Task<string?> ReadRequestHashAsync(NpgsqlConnection connection, NpgsqlTransaction transaction, TenantId tenantId, Guid exportId, CancellationToken cancellationToken)
    {
        await using var command = new NpgsqlCommand("select request_sha256 from platform.tenant_data_export_job where tenant_id=$1 and id=$2", connection, transaction);
        command.Parameters.AddWithValue(tenantId.Value); command.Parameters.AddWithValue(exportId);
        return await command.ExecuteScalarAsync(cancellationToken) as string;
    }

    private async Task SetFailureAsync(TenantId tenantId, Guid exportId, Guid leaseToken, string code, CancellationToken cancellationToken)
    {
        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        await using var transaction = await connection.BeginTransactionAsync(cancellationToken);
        await SetTenantAsync(connection, transaction, tenantId, cancellationToken);
        await using var update = new NpgsqlCommand("update platform.tenant_data_export_job set status='Failed',failure_code=$3,completed_at=now(),lease_until=null,lease_token=null where tenant_id=$1 and id=$2 and status='Running' and lease_token=$4", connection, transaction);
        update.Parameters.AddWithValue(tenantId.Value); update.Parameters.AddWithValue(exportId); update.Parameters.AddWithValue(code); update.Parameters.AddWithValue(leaseToken);
        if (await update.ExecuteNonQueryAsync(cancellationToken) == 1)
        {
            await NpgsqlAuditWriter.WriteAsync(connection, transaction, new AuditEntry(Guid.CreateVersion7(), tenantId, null, null, "System", null, null,
                "platform", "platform.tenant_export.failed", "tenant_data_export_job", exportId, null, JsonSerializer.Serialize(new { failureCode = code }), null,
                "platform-tenant-export", exportId, System.Diagnostics.Activity.Current?.TraceId.ToString(), clock.GetUtcNow(), null), cancellationToken);
        }
        await transaction.CommitAsync(cancellationToken);
    }

    private static string SafeFailure(Exception exception) => exception switch
    {
        TenantExportSizeLimitException => "export.size_limit_exceeded",
        PlatformFileStorageUnavailableException => "export.file_storage_unavailable",
        _ => "export.owner_dataset_unavailable"
    };

    private static TenantDataExportJob Read(NpgsqlDataReader reader, TenantId tenantId)
    {
        var coverage = reader.GetString(9);
        return new(reader.GetGuid(0), tenantId, reader.GetGuid(1), reader.GetString(2), reader.GetInt32(3), reader.GetFieldValue<DateTimeOffset>(4),
            reader.IsDBNull(5) ? null : reader.GetFieldValue<DateTimeOffset>(5), reader.IsDBNull(6) ? null : reader.GetGuid(6),
            reader.IsDBNull(7) ? null : reader.GetInt64(7), reader.IsDBNull(8) ? null : reader.GetString(8),
            JsonSerializer.Deserialize<IReadOnlyList<TenantExportDatasetResult>>(coverage, JsonOptions) ?? [], reader.IsDBNull(10) ? null : reader.GetString(10));
    }

    private static async Task SetTenantAsync(NpgsqlConnection connection, NpgsqlTransaction transaction, TenantId tenantId, CancellationToken cancellationToken)
    {
        await using var scope = new NpgsqlCommand("select set_config('app.tenant_id',$1,true)", connection, transaction);
        scope.Parameters.AddWithValue(tenantId.Value.ToString("D"));
        await scope.ExecuteNonQueryAsync(cancellationToken);
    }

    private sealed class BoundedMemoryStream(long limit) : MemoryStream
    {
        public override void Write(byte[] buffer, int offset, int count) { Ensure(count); base.Write(buffer, offset, count); }
        public override void Write(ReadOnlySpan<byte> buffer) { Ensure(buffer.Length); base.Write(buffer); }
        public override ValueTask WriteAsync(ReadOnlyMemory<byte> buffer, CancellationToken cancellationToken = default) { Ensure(buffer.Length); return base.WriteAsync(buffer, cancellationToken); }
        public override Task WriteAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken) { Ensure(count); return base.WriteAsync(buffer, offset, count, cancellationToken); }
        public override void WriteByte(byte value) { Ensure(1); base.WriteByte(value); }
        public override void SetLength(long value) { if (value > limit) throw new TenantExportSizeLimitException(); base.SetLength(value); }
        private void Ensure(int count) { if (Length + count > limit) throw new TenantExportSizeLimitException(); }
    }

    private sealed class HashingWriteStream(Stream inner) : Stream
    {
        private readonly IncrementalHash hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        public long BytesWritten { get; private set; }
        public string GetHash() => Convert.ToHexStringLower(hash.GetHashAndReset());
        public override bool CanRead => false; public override bool CanSeek => false; public override bool CanWrite => true;
        public override long Length => BytesWritten; public override long Position { get => BytesWritten; set => throw new NotSupportedException(); }
        public override void Flush() => inner.Flush(); public override Task FlushAsync(CancellationToken cancellationToken) => inner.FlushAsync(cancellationToken);
        public override void Write(byte[] buffer, int offset, int count) { inner.Write(buffer, offset, count); hash.AppendData(buffer, offset, count); BytesWritten += count; }
        public override void Write(ReadOnlySpan<byte> buffer) { inner.Write(buffer); hash.AppendData(buffer); BytesWritten += buffer.Length; }
        public override async ValueTask WriteAsync(ReadOnlyMemory<byte> buffer, CancellationToken cancellationToken = default) { await inner.WriteAsync(buffer, cancellationToken); hash.AppendData(buffer.Span); BytesWritten += buffer.Length; }
        public override int Read(byte[] buffer, int offset, int count) => throw new NotSupportedException();
        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
        public override void SetLength(long value) => throw new NotSupportedException();
        protected override void Dispose(bool disposing) { if (disposing) hash.Dispose(); base.Dispose(disposing); }
    }
}

public sealed class TenantDataExportException(string code, bool conflict = false) : Exception(code)
{
    public string Code { get; } = code;
    public bool Conflict { get; } = conflict;
}

public sealed class TenantExportSizeLimitException() : Exception("export.size_limit_exceeded");
