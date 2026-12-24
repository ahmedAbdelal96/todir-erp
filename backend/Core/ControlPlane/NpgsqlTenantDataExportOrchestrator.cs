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

        // The committed request is the queue. HTTP never builds the archive.
        return job;
    }

    // Discover only tenant identifiers from the Platform owner, then use the same
    // RLS context as an authenticated tenant for every queue operation.
    public async Task ProcessPendingAsync(CancellationToken cancellationToken = default)
    {
        var after = Guid.Empty;
        while (true)
        {
            var tenants = new List<Guid>();
            await using (var connection = await dataSource.OpenConnectionAsync(cancellationToken))
            await using (var command = new NpgsqlCommand("select id from platform.tenant where id>$1 order by id limit 100", connection))
            {
                command.Parameters.AddWithValue(after);
                await using var reader = await command.ExecuteReaderAsync(cancellationToken);
                while (await reader.ReadAsync(cancellationToken)) tenants.Add(reader.GetGuid(0));
            }
            if (tenants.Count == 0) return;
            foreach (var tenant in tenants)
                await ProcessTenantPendingAsync(new(tenant), cancellationToken);
            after = tenants[^1];
        }
    }

    public async Task ProcessTenantPendingAsync(TenantId tenantId, CancellationToken cancellationToken = default)
    {
        var jobs = new List<(Guid Id, Guid Requester)>();
        await using (var connection = await dataSource.OpenConnectionAsync(cancellationToken))
        await using (var transaction = await connection.BeginTransactionAsync(cancellationToken))
        {
            await SetTenantAsync(connection, transaction, tenantId, cancellationToken);
            // A crashed final attempt is terminal; an explicit new request is required.
            await using (var exhausted = new NpgsqlCommand("update platform.tenant_data_export_job set status='Failed',failure_code='export.attempts_exhausted',completed_at=now(),lease_token=null,lease_until=null where tenant_id=$1 and status='Running' and lease_until<=now() and attempt>=3", connection, transaction))
            {
                exhausted.Parameters.AddWithValue(tenantId.Value);
                await exhausted.ExecuteNonQueryAsync(cancellationToken);
            }
            await using (var select = new NpgsqlCommand("select id,requested_by from platform.tenant_data_export_job where tenant_id=$1 and attempt<3 and (status='Requested' or (status='Running' and lease_until<=now())) order by requested_at,id limit 3", connection, transaction))
            {
                select.Parameters.AddWithValue(tenantId.Value);
                await using var reader = await select.ExecuteReaderAsync(cancellationToken);
                while (await reader.ReadAsync(cancellationToken)) jobs.Add((reader.GetGuid(0),reader.GetGuid(1)));
            }
            await transaction.CommitAsync(cancellationToken);
        }
        foreach (var job in jobs)
            await RunAsync(tenantId, job.Requester, job.Id, cancellationToken);
    }

    public async Task<TenantDataExportJob> RetryAsync(TenantId tenantId, Guid requesterId, Guid exportId, CancellationToken cancellationToken = default)
    {
        if (requesterId == Guid.Empty || exportId == Guid.Empty) throw new TenantDataExportException("platform.tenant_export_request_invalid");
        await using (var connection = await dataSource.OpenConnectionAsync(cancellationToken))
        await using (var transaction = await connection.BeginTransactionAsync(cancellationToken))
        {
            await SetTenantAsync(connection, transaction, tenantId, cancellationToken);
            await using var update = new NpgsqlCommand("update platform.tenant_data_export_job set status='Requested',completed_at=null,failure_code=null,coverage='[]'::jsonb where tenant_id=$1 and id=$2 and status='Failed' and attempt<3", connection, transaction);
            update.Parameters.AddWithValue(tenantId.Value); update.Parameters.AddWithValue(exportId);
            if (await update.ExecuteNonQueryAsync(cancellationToken) == 1)
                await NpgsqlAuditWriter.WriteAsync(connection, transaction, new AuditEntry(Guid.CreateVersion7(), tenantId, null, null, "Human", requesterId, null,
                    "platform", "platform.tenant_export.retried", "tenant_data_export_job", exportId, null, null, null,
                    "platform-tenant-export", exportId, System.Diagnostics.Activity.Current?.TraceId.ToString(), clock.GetUtcNow(), null), cancellationToken);
            await transaction.CommitAsync(cancellationToken);
        }
        return await LoadAsync(tenantId, requesterId, exportId, cancellationToken) ?? throw new TenantDataExportException("platform.tenant_export_unavailable");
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
        return await files.ReadAsync(tenantId, exportId, job.FileId.Value, cancellationToken);
    }

    private async Task<TenantDataExportJob> RunAsync(TenantId tenantId, Guid requesterId, Guid exportId, CancellationToken cancellationToken)
    {
        var leaseToken = Guid.CreateVersion7();
        await using (var connection = await dataSource.OpenConnectionAsync(cancellationToken))
        await using (var transaction = await connection.BeginTransactionAsync(cancellationToken))
        {
            await SetTenantAsync(connection, transaction, tenantId, cancellationToken);
            await using var claim = new NpgsqlCommand("update platform.tenant_data_export_job set status='Running',attempt=attempt+1,lease_token=$3,lease_until=now()+interval '5 minutes',started_at=now(),failure_code=null where tenant_id=$1 and id=$2 and attempt<3 and (status='Requested' or (status='Running' and lease_until<=now())) returning id", connection, transaction);
            claim.Parameters.AddWithValue(tenantId.Value); claim.Parameters.AddWithValue(exportId); claim.Parameters.AddWithValue(leaseToken);
            var claimed = await claim.ExecuteScalarAsync(cancellationToken) is not null;
            await transaction.CommitAsync(cancellationToken);
            if (!claimed) return await LoadAsync(tenantId, requesterId, exportId, cancellationToken) ?? throw new TenantDataExportException("platform.tenant_export_unavailable");
        }

        var asOf = clock.GetUtcNow();
        var results = new List<TenantExportDatasetResult>();
        await using var archive = new TenantExportSpool(NpgsqlGeneratedTenantExportFileStore.MaximumExportBytes);
        try
        {
            long remainingDatasetBytes = 2L * 1024 * 1024 * 1024;
            using (var zip = new ZipArchive(archive, ZipArchiveMode.Create, leaveOpen: true))
            {
                var providers = contributions.OrderBy(item => item.OwnerModule, StringComparer.Ordinal).ThenBy(item => item.DatasetCode, StringComparer.Ordinal).ToArray();
                var completeOwners = providers.Where(item => item.CoversEntireOwner).Select(item => item.OwnerModule).ToHashSet(StringComparer.Ordinal);
                foreach (var provider in providers)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    if (!await RefreshLeaseAsync(tenantId, exportId, leaseToken, cancellationToken))
                        throw new TenantDataExportException("platform.tenant_export_lease_lost", true);
                    var entry = zip.CreateEntry($"datasets/{provider.OwnerModule}/{provider.DatasetCode}.{provider.FileExtension}", CompressionLevel.Fastest);
                    try
                    {
                        await using var entryStream = entry.Open();
                        using var hashingStream = new HashingWriteStream(entryStream, remainingDatasetBytes);
                        try
                        {
                            var count = await provider.WriteAsync(tenantId, hashingStream, cancellationToken);
                            results.Add(new(provider.DatasetCode, provider.OwnerModule, count, hashingStream.BytesWritten,
                                hashingStream.GetHash(), "Included"));
                        }
                        finally { remainingDatasetBytes -= hashingStream.BytesWritten; }
                    }
                    catch (OperationCanceledException) { throw; }
                    catch (TenantExportSizeLimitException) { throw; }
                    catch (Exception exception) when (exception is not OutOfMemoryException and not StackOverflowException)
                    {
                        results.Add(new(provider.DatasetCode, provider.OwnerModule, 0, 0, string.Empty, "Failed", SafeFailure(exception)));
                    }
                }

                var expectedOwners = modules.Select(item => item.Manifest.Id)
                    .Where(id => id != "platform-kernel").Append("platform")
                    .Concat(providers.Select(item => item.OwnerModule)).Distinct(StringComparer.Ordinal);
                foreach (var owner in expectedOwners.OrderBy(id => id, StringComparer.Ordinal))
                    if (!completeOwners.Contains(owner))
                        results.Add(new($"{owner}.unavailable", owner, 0, 0, string.Empty, "Unavailable", "export.owner_coverage_incomplete"));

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
            await archive.FlushAsync(cancellationToken);
            archive.Position = 0;
        }
        catch (Exception exception) when (exception is not OperationCanceledException and not OutOfMemoryException and not StackOverflowException)
        {
            await SetFailureAsync(tenantId, exportId, leaseToken, SafeFailure(exception), cancellationToken);
            return await LoadAsync(tenantId, requesterId, exportId, cancellationToken) ?? throw new TenantDataExportException("platform.tenant_export_unavailable");
        }

        try
        {
            if (!await RefreshLeaseAsync(tenantId, exportId, leaseToken, cancellationToken))
                return await LoadAsync(tenantId, requesterId, exportId, cancellationToken) ?? throw new TenantDataExportException("platform.tenant_export_unavailable");
            await files.StoreAsync(tenantId, requesterId, exportId, leaseToken, $"customer-export-{exportId:N}.zip", archive, results, cancellationToken);
        }
        catch (InvalidOperationException exception) when (exception.Message == "platform.tenant_export_lease_lost")
        {
            return await LoadAsync(tenantId, requesterId, exportId, cancellationToken) ?? throw new TenantDataExportException("platform.tenant_export_unavailable");
        }
        catch (PlatformFileStorageUnavailableException)
        {
            await SetFailureAsync(tenantId, exportId, leaseToken, "export.file_storage_unavailable", cancellationToken);
            return await LoadAsync(tenantId, requesterId, exportId, cancellationToken) ?? throw new TenantDataExportException("platform.tenant_export_unavailable");
        }
        return await LoadAsync(tenantId, requesterId, exportId, cancellationToken) ?? throw new TenantDataExportException("platform.tenant_export_unavailable");
    }

    private async Task<bool> RefreshLeaseAsync(TenantId tenantId, Guid exportId, Guid leaseToken, CancellationToken cancellationToken)
    {
        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        await using var transaction = await connection.BeginTransactionAsync(cancellationToken);
        await SetTenantAsync(connection, transaction, tenantId, cancellationToken);
        await using var update = new NpgsqlCommand("update platform.tenant_data_export_job set lease_until=now()+interval '5 minutes' where tenant_id=$1 and id=$2 and status='Running' and lease_token=$3", connection, transaction);
        update.Parameters.AddWithValue(tenantId.Value); update.Parameters.AddWithValue(exportId); update.Parameters.AddWithValue(leaseToken);
        var refreshed = await update.ExecuteNonQueryAsync(cancellationToken) == 1;
        await transaction.CommitAsync(cancellationToken);
        return refreshed;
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

    private sealed class HashingWriteStream(Stream inner, long limit) : Stream
    {
        private readonly IncrementalHash hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        public long BytesWritten { get; private set; }
        public string GetHash() => Convert.ToHexStringLower(hash.GetHashAndReset());
        public override bool CanRead => false; public override bool CanSeek => false; public override bool CanWrite => true;
        public override long Length => BytesWritten; public override long Position { get => BytesWritten; set => throw new NotSupportedException(); }
        public override void Flush() => inner.Flush(); public override Task FlushAsync(CancellationToken cancellationToken) => inner.FlushAsync(cancellationToken);
        private void Ensure(int count) { if (count > limit - BytesWritten) throw new TenantExportSizeLimitException(); }
        public override void Write(byte[] buffer, int offset, int count) { Ensure(count); inner.Write(buffer, offset, count); hash.AppendData(buffer, offset, count); BytesWritten += count; }
        public override void Write(ReadOnlySpan<byte> buffer) { Ensure(buffer.Length); inner.Write(buffer); hash.AppendData(buffer); BytesWritten += buffer.Length; }
        public override async ValueTask WriteAsync(ReadOnlyMemory<byte> buffer, CancellationToken cancellationToken = default) { Ensure(buffer.Length); await inner.WriteAsync(buffer, cancellationToken); hash.AppendData(buffer.Span); BytesWritten += buffer.Length; }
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
