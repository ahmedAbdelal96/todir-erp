using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Modules.Inventory.DTOs;
using Modules.Inventory.Entities;
using Npgsql;
using Shared.Primitives.Identifiers;

namespace Modules.Inventory.Repositories;

/// <summary>Persists resumable opening-stock batches while delegating every stock effect to Inventory's movement path.</summary>
public sealed class InventoryOpeningBatchRepository(NpgsqlDataSource dataSource, InventoryRepository inventory)
{
    private const int MaximumBatchLines = 500;
    private const string SourceModule = "inventory";

    public async Task<OpeningStockBatchView> CreateAsync(TenantId tenant, Guid actor, Guid entity,
        CreateOpeningStockBatchRequest request, CancellationToken cancellationToken)
    {
        ValidateRequest(request);
        var normalized = request with
        {
            Lines = request.Lines.Select(line => line with
            {
                ExternalLineIdentity = line.ExternalLineIdentity.Trim(),
                LegacyReference = string.IsNullOrWhiteSpace(line.LegacyReference) ? null : line.LegacyReference.Trim(),
                Movement = line.Movement with { IdempotencyKey = string.Empty, SourceModule = SourceModule, SourceDocumentId = null }
            }).ToArray()
        };
        var payloadHash = Hash(normalized);
        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        await using var transaction = await connection.BeginTransactionAsync(cancellationToken);
        await SetTenantAsync(connection, transaction, tenant, cancellationToken);

        await using (var keyLock = new NpgsqlCommand("select pg_advisory_xact_lock(hashtextextended($1,0))", connection, transaction))
        {
            keyLock.Parameters.AddWithValue($"inventory-opening:{tenant.Value:D}:{entity:D}:{request.IdempotencyKey}");
            await keyLock.ExecuteNonQueryAsync(cancellationToken);
        }

        await using (var existing = new NpgsqlCommand("select id,request_hash from business_inventory.opening_stock_batch where tenant_id=$1 and legal_entity_id=$2 and idempotency_key=$3 for update", connection, transaction))
        {
            existing.Parameters.AddWithValue(tenant.Value);
            existing.Parameters.AddWithValue(entity);
            existing.Parameters.AddWithValue(request.IdempotencyKey);
            await using var reader = await existing.ExecuteReaderAsync(cancellationToken);
            if (await reader.ReadAsync(cancellationToken))
            {
                var id = reader.GetGuid(0);
                if (!StringComparer.Ordinal.Equals(reader.GetString(1).Trim(), payloadHash))
                    throw new InventoryException("inventory.idempotency_conflict");
                await reader.DisposeAsync();
                var replay = await ReadInTransactionAsync(connection, transaction, tenant, entity, id, true, cancellationToken);
                await transaction.CommitAsync(cancellationToken);
                return replay;
            }
        }

        var batchId = Guid.CreateVersion7();
        var now = DateTimeOffset.UtcNow;
        await using (var insert = new NpgsqlCommand("insert into business_inventory.opening_stock_batch(tenant_id,legal_entity_id,id,idempotency_key,request_hash,status,created_by,created_at,updated_at) values($1,$2,$3,$4,$5,'Draft',$6,$7,$7)", connection, transaction))
        {
            insert.Parameters.AddWithValue(tenant.Value);
            insert.Parameters.AddWithValue(entity);
            insert.Parameters.AddWithValue(batchId);
            insert.Parameters.AddWithValue(request.IdempotencyKey);
            insert.Parameters.AddWithValue(payloadHash);
            insert.Parameters.AddWithValue(actor);
            insert.Parameters.AddWithValue(now);
            await insert.ExecuteNonQueryAsync(cancellationToken);
        }

        for (var index = 0; index < normalized.Lines.Count; index++)
        {
            var line = normalized.Lines[index];
            var lineId = Guid.CreateVersion7();
            var serialized = JsonSerializer.Serialize(line.Movement);
            await using var insert = new NpgsqlCommand("insert into business_inventory.opening_stock_batch_line(tenant_id,legal_entity_id,id,batch_id,line_number,external_line_identity,legacy_reference,request_payload,request_hash,status,created_at,updated_at) values($1,$2,$3,$4,$5,$6,$7,$8::jsonb,$9,'Draft',$10,$10)", connection, transaction);
            insert.Parameters.AddWithValue(tenant.Value);
            insert.Parameters.AddWithValue(entity);
            insert.Parameters.AddWithValue(lineId);
            insert.Parameters.AddWithValue(batchId);
            insert.Parameters.AddWithValue(index + 1);
            insert.Parameters.AddWithValue(line.ExternalLineIdentity.Trim());
            insert.Parameters.AddWithValue((object?)line.LegacyReference?.Trim() ?? DBNull.Value);
            insert.Parameters.AddWithValue(serialized);
            insert.Parameters.AddWithValue(Hash(line.Movement));
            insert.Parameters.AddWithValue(now);
            await insert.ExecuteNonQueryAsync(cancellationToken);
        }

        var result = await ReadInTransactionAsync(connection, transaction, tenant, entity, batchId, false, cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return result;
    }

    public async Task<OpeningStockBatchView> GetAsync(TenantId tenant, Guid entity, Guid batchId, CancellationToken cancellationToken)
    {
        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        await using var transaction = await connection.BeginTransactionAsync(cancellationToken);
        await SetTenantAsync(connection, transaction, tenant, cancellationToken);
        var result = await ReadInTransactionAsync(connection, transaction, tenant, entity, batchId, false, cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return result;
    }

    public async Task<OpeningStockBatchView?> GetByIdempotencyKeyAsync(TenantId tenant, Guid entity, string idempotencyKey,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(idempotencyKey) || idempotencyKey.Length > 200) return null;
        Guid? batchId;
        await using (var connection = await dataSource.OpenConnectionAsync(cancellationToken))
        await using (var transaction = await connection.BeginTransactionAsync(cancellationToken))
        {
            await SetTenantAsync(connection, transaction, tenant, cancellationToken);
            await using var command = new NpgsqlCommand("select id from business_inventory.opening_stock_batch where tenant_id=$1 and legal_entity_id=$2 and idempotency_key=$3", connection, transaction);
            command.Parameters.AddWithValue(tenant.Value);
            command.Parameters.AddWithValue(entity);
            command.Parameters.AddWithValue(idempotencyKey);
            batchId = await command.ExecuteScalarAsync(cancellationToken) is Guid foundId ? foundId : null;
            await transaction.CommitAsync(cancellationToken);
        }
        return batchId is { } id ? await GetAsync(tenant, entity, id, cancellationToken) : null;
    }

    public async Task<OpeningStockBatchView> CorrectLineAsync(TenantId tenant, Guid actor, Guid entity, Guid batchId, Guid lineId,
        CorrectOpeningStockBatchLineRequest request, Guid correlationId, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(request.ExpectedRequestHash) || request.ExpectedRequestHash.Length != 64
            || request.Movement is null || request.Movement.EnteredQuantity <= 0m)
            throw new InventoryException("inventory.opening_batch_line_invalid");
        var movement = request.Movement with { IdempotencyKey = string.Empty, SourceModule = SourceModule, SourceDocumentId = null };
        var payload = JsonSerializer.Serialize(movement);
        var requestHash = Hash(movement);
        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        await using var transaction = await connection.BeginTransactionAsync(cancellationToken);
        await SetTenantAsync(connection, transaction, tenant, cancellationToken);

        string batchStatus;
        await using (var header = new NpgsqlCommand("select status from business_inventory.opening_stock_batch where tenant_id=$1 and legal_entity_id=$2 and id=$3 for update", connection, transaction))
        {
            header.Parameters.AddWithValue(tenant.Value);
            header.Parameters.AddWithValue(entity);
            header.Parameters.AddWithValue(batchId);
            batchStatus = (string?)await header.ExecuteScalarAsync(cancellationToken)
                ?? throw new InventoryException("inventory.opening_batch_not_found");
        }
        if (batchStatus == "Posted") throw new InventoryException("inventory.opening_batch_immutable");

        string externalIdentity;
        await using (var line = new NpgsqlCommand("select external_line_identity from business_inventory.opening_stock_batch_line where tenant_id=$1 and legal_entity_id=$2 and batch_id=$3 and id=$4 and request_hash=$5 and status in ('Draft','Failed') and operation_id is null for update", connection, transaction))
        {
            line.Parameters.AddWithValue(tenant.Value);
            line.Parameters.AddWithValue(entity);
            line.Parameters.AddWithValue(batchId);
            line.Parameters.AddWithValue(lineId);
            line.Parameters.AddWithValue(request.ExpectedRequestHash);
            externalIdentity = (string?)await line.ExecuteScalarAsync(cancellationToken)
                ?? throw new InventoryException("inventory.opening_batch_line_version_conflict");
        }
        var commandIdentity = LineCommandIdentity(batchId, externalIdentity);
        await using (var idempotencyLock = new NpgsqlCommand("select pg_advisory_xact_lock(hashtextextended($1,0))", connection, transaction))
        {
            idempotencyLock.Parameters.AddWithValue($"inventory:{tenant.Value:D}:{entity:D}:inventory:{commandIdentity}");
            await idempotencyLock.ExecuteNonQueryAsync(cancellationToken);
        }
        await using (var applied = new NpgsqlCommand("select 1 from business_inventory.inventory_operation where tenant_id=$1 and legal_entity_id=$2 and source_module='inventory' and source_document_id=$3 and idempotency_key=$4", connection, transaction))
        {
            applied.Parameters.AddWithValue(tenant.Value);
            applied.Parameters.AddWithValue(entity);
            applied.Parameters.AddWithValue(batchId);
            applied.Parameters.AddWithValue(commandIdentity);
            if (await applied.ExecuteScalarAsync(cancellationToken) is not null)
                throw new InventoryException("inventory.opening_batch_line_already_applied");
        }

        await using (var update = new NpgsqlCommand("update business_inventory.opening_stock_batch_line set request_payload=$6::jsonb,request_hash=$7,status='Draft',error_code=null,updated_at=$8 where tenant_id=$1 and legal_entity_id=$2 and batch_id=$3 and id=$4 and request_hash=$5 and status in ('Draft','Failed') and operation_id is null", connection, transaction))
        {
            update.Parameters.AddWithValue(tenant.Value);
            update.Parameters.AddWithValue(entity);
            update.Parameters.AddWithValue(batchId);
            update.Parameters.AddWithValue(lineId);
            update.Parameters.AddWithValue(request.ExpectedRequestHash);
            update.Parameters.AddWithValue(payload);
            update.Parameters.AddWithValue(requestHash);
            update.Parameters.AddWithValue(DateTimeOffset.UtcNow);
            if (await update.ExecuteNonQueryAsync(cancellationToken) != 1)
                throw new InventoryException("inventory.opening_batch_line_version_conflict");
        }
        if (batchStatus == "Failed")
        {
            await using var reopen = new NpgsqlCommand("update business_inventory.opening_stock_batch set status='Draft',updated_at=$4 where tenant_id=$1 and legal_entity_id=$2 and id=$3", connection, transaction);
            reopen.Parameters.AddWithValue(tenant.Value);
            reopen.Parameters.AddWithValue(entity);
            reopen.Parameters.AddWithValue(batchId);
            reopen.Parameters.AddWithValue(DateTimeOffset.UtcNow);
            await reopen.ExecuteNonQueryAsync(cancellationToken);
        }
        await using (var audit = new NpgsqlCommand("insert into business_inventory.inventory_audit(tenant_id,id,legal_entity_id,actor_id,action,entity_type,entity_id,occurred_at,correlation_id) values($1,$2,$3,$4,'opening_batch.line_corrected','OpeningStockBatchLine',$5,$6,$7)", connection, transaction))
        {
            audit.Parameters.AddWithValue(tenant.Value);
            audit.Parameters.AddWithValue(Guid.CreateVersion7());
            audit.Parameters.AddWithValue(entity);
            audit.Parameters.AddWithValue(actor);
            audit.Parameters.AddWithValue(lineId);
            audit.Parameters.AddWithValue(DateTimeOffset.UtcNow);
            audit.Parameters.AddWithValue(correlationId);
            await audit.ExecuteNonQueryAsync(cancellationToken);
        }
        var result = await ReadInTransactionAsync(connection, transaction, tenant, entity, batchId, false, cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return result;
    }

    public async Task<IReadOnlyList<Guid>?> GetWarehouseIdsAsync(TenantId tenant, Guid entity, Guid batchId,
        CancellationToken cancellationToken)
    {
        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        await using var transaction = await connection.BeginTransactionAsync(cancellationToken);
        await SetTenantAsync(connection, transaction, tenant, cancellationToken);
        var warehouses = new List<Guid>();
        await using (var command = new NpgsqlCommand("select request_hash,request_payload::text from business_inventory.opening_stock_batch_line where tenant_id=$1 and legal_entity_id=$2 and batch_id=$3 order by line_number", connection, transaction))
        {
            command.Parameters.AddWithValue(tenant.Value);
            command.Parameters.AddWithValue(entity);
            command.Parameters.AddWithValue(batchId);
            await using var reader = await command.ExecuteReaderAsync(cancellationToken);
            while (await reader.ReadAsync(cancellationToken))
            {
                var movement = JsonSerializer.Deserialize<ConfirmStockMovementRequest>(reader.GetString(1))
                    ?? throw new InventoryException("inventory.opening_batch_line_invalid");
                if (!StringComparer.Ordinal.Equals(Hash(movement), reader.GetString(0).Trim()))
                    throw new InventoryException("inventory.opening_batch_line_integrity_failed");
                warehouses.Add(movement.WarehouseId);
            }
        }
        await transaction.CommitAsync(cancellationToken);
        return warehouses.Count == 0 ? null : warehouses.Distinct().ToArray();
    }

    public async Task<bool> RequiresValuationPermissionAsync(TenantId tenant, Guid entity, Guid batchId,
        CancellationToken cancellationToken)
    {
        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        await using var transaction = await connection.BeginTransactionAsync(cancellationToken);
        await SetTenantAsync(connection, transaction, tenant, cancellationToken);
        var requiresPermission = false;
        await using (var command = new NpgsqlCommand("select request_hash,request_payload::text from business_inventory.opening_stock_batch_line where tenant_id=$1 and legal_entity_id=$2 and batch_id=$3", connection, transaction))
        {
            command.Parameters.AddWithValue(tenant.Value);
            command.Parameters.AddWithValue(entity);
            command.Parameters.AddWithValue(batchId);
            await using var reader = await command.ExecuteReaderAsync(cancellationToken);
            while (await reader.ReadAsync(cancellationToken))
            {
                var movement = JsonSerializer.Deserialize<ConfirmStockMovementRequest>(reader.GetString(1))
                    ?? throw new InventoryException("inventory.opening_batch_line_invalid");
                if (!StringComparer.Ordinal.Equals(Hash(movement), reader.GetString(0).Trim()))
                    throw new InventoryException("inventory.opening_batch_line_integrity_failed");
                requiresPermission |= movement.UnitCost is not null || movement.CurrencyCode is not null;
            }
        }
        await transaction.CommitAsync(cancellationToken);
        return requiresPermission;
    }

    public async Task<OpeningStockBatchValidationView> ValidateAsync(TenantId tenant, Guid actor, Guid entity,
        Guid batchId, Guid correlationId, CancellationToken cancellationToken)
    {
        var lines = new List<(Guid Id, string Identity, string Status, string RequestHash, string Payload)>();
        await using (var connection = await dataSource.OpenConnectionAsync(cancellationToken))
        await using (var transaction = await connection.BeginTransactionAsync(cancellationToken))
        {
            await SetTenantAsync(connection, transaction, tenant, cancellationToken);
            await using (var exists = new NpgsqlCommand("select 1 from business_inventory.opening_stock_batch where tenant_id=$1 and legal_entity_id=$2 and id=$3", connection, transaction))
            {
                exists.Parameters.AddWithValue(tenant.Value);
                exists.Parameters.AddWithValue(entity);
                exists.Parameters.AddWithValue(batchId);
                if (await exists.ExecuteScalarAsync(cancellationToken) is null)
                    throw new InventoryException("inventory.opening_batch_not_found");
            }
            await using (var command = new NpgsqlCommand("select id,external_line_identity,status,request_hash,request_payload::text from business_inventory.opening_stock_batch_line where tenant_id=$1 and legal_entity_id=$2 and batch_id=$3 order by line_number", connection, transaction))
            {
                command.Parameters.AddWithValue(tenant.Value);
                command.Parameters.AddWithValue(entity);
                command.Parameters.AddWithValue(batchId);
                await using var reader = await command.ExecuteReaderAsync(cancellationToken);
                while (await reader.ReadAsync(cancellationToken))
                    lines.Add((reader.GetGuid(0), reader.GetString(1), reader.GetString(2), reader.GetString(3).Trim(), reader.GetString(4)));
            }
            await transaction.CommitAsync(cancellationToken);
        }

        var results = new List<OpeningStockBatchLineValidation>(lines.Count);
        foreach (var line in lines)
        {
            if (line.Status == "Posted")
            {
                results.Add(new(line.Id, line.Identity, true, null));
                continue;
            }
            var movement = JsonSerializer.Deserialize<ConfirmStockMovementRequest>(line.Payload)
                ?? throw new InventoryException("inventory.opening_batch_line_invalid");
            if (!StringComparer.Ordinal.Equals(Hash(movement), line.RequestHash))
            {
                results.Add(new(line.Id, line.Identity, false, "inventory.opening_batch_line_integrity_failed"));
                continue;
            }
            movement = movement with
            {
                SourceModule = SourceModule,
                SourceDocumentId = batchId,
                IdempotencyKey = LineCommandIdentity(batchId, line.Identity)
            };
            var errorCode = await inventory.ValidateOpeningAsync(tenant, actor, entity, movement, correlationId, cancellationToken);
            results.Add(new(line.Id, line.Identity, errorCode is null, errorCode));
        }
        return new(batchId, results.Count(result => result.IsValid), results.Count(result => !result.IsValid), results);
    }

    public async Task<OpeningStockBatchView> PostAsync(TenantId tenant, Guid actor, Guid entity, Guid batchId,
        Guid correlationId, string? traceParent, CancellationToken cancellationToken)
    {
        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        await using var transaction = await connection.BeginTransactionAsync(cancellationToken);
        await SetTenantAsync(connection, transaction, tenant, cancellationToken);

        string status;
        await using (var header = new NpgsqlCommand("select status from business_inventory.opening_stock_batch where tenant_id=$1 and legal_entity_id=$2 and id=$3 for update", connection, transaction))
        {
            header.Parameters.AddWithValue(tenant.Value);
            header.Parameters.AddWithValue(entity);
            header.Parameters.AddWithValue(batchId);
            status = (string?)await header.ExecuteScalarAsync(cancellationToken)
                ?? throw new InventoryException("inventory.opening_batch_not_found");
        }
        if (status == "Posted")
        {
            var posted = await ReadInTransactionAsync(connection, transaction, tenant, entity, batchId, true, cancellationToken);
            await transaction.CommitAsync(cancellationToken);
            return posted;
        }

        var lines = new List<(Guid Id, string Identity, string Status, string RequestHash, string Payload)>();
        await using (var command = new NpgsqlCommand("select id,external_line_identity,status,request_hash,request_payload::text from business_inventory.opening_stock_batch_line where tenant_id=$1 and legal_entity_id=$2 and batch_id=$3 order by line_number", connection, transaction))
        {
            command.Parameters.AddWithValue(tenant.Value);
            command.Parameters.AddWithValue(entity);
            command.Parameters.AddWithValue(batchId);
            await using var reader = await command.ExecuteReaderAsync(cancellationToken);
            while (await reader.ReadAsync(cancellationToken))
                lines.Add((reader.GetGuid(0), reader.GetString(1), reader.GetString(2), reader.GetString(3).Trim(), reader.GetString(4)));
        }

        foreach (var line in lines.Where(line => line.Status != "Posted"))
        {
            var movement = JsonSerializer.Deserialize<ConfirmStockMovementRequest>(line.Payload)
                ?? throw new InventoryException("inventory.opening_batch_line_invalid");
            if (!StringComparer.Ordinal.Equals(Hash(movement), line.RequestHash))
                throw new InventoryException("inventory.opening_batch_line_integrity_failed");
            movement = movement with
            {
                SourceModule = SourceModule,
                SourceDocumentId = batchId,
                IdempotencyKey = LineCommandIdentity(batchId, line.Identity)
            };
            try
            {
                var operation = await inventory.OpenAsync(tenant, actor, entity, movement, correlationId, traceParent, cancellationToken);
                await using var update = new NpgsqlCommand("update business_inventory.opening_stock_batch_line set status='Posted',operation_id=$4,error_code=null,updated_at=$5 where tenant_id=$1 and legal_entity_id=$2 and id=$3", connection, transaction);
                update.Parameters.AddWithValue(tenant.Value);
                update.Parameters.AddWithValue(entity);
                update.Parameters.AddWithValue(line.Id);
                update.Parameters.AddWithValue(operation.OperationId);
                update.Parameters.AddWithValue(DateTimeOffset.UtcNow);
                await update.ExecuteNonQueryAsync(cancellationToken);
            }
            catch (InventoryException exception)
            {
                await using var update = new NpgsqlCommand("update business_inventory.opening_stock_batch_line set status='Failed',error_code=$4,updated_at=$5 where tenant_id=$1 and legal_entity_id=$2 and id=$3", connection, transaction);
                update.Parameters.AddWithValue(tenant.Value);
                update.Parameters.AddWithValue(entity);
                update.Parameters.AddWithValue(line.Id);
                update.Parameters.AddWithValue(exception.Code);
                update.Parameters.AddWithValue(DateTimeOffset.UtcNow);
                await update.ExecuteNonQueryAsync(cancellationToken);
            }
        }

        await using (var update = new NpgsqlCommand("update business_inventory.opening_stock_batch set status=case when not exists(select 1 from business_inventory.opening_stock_batch_line l where l.tenant_id=$1 and l.legal_entity_id=$2 and l.batch_id=$3 and l.status<>'Posted') then 'Posted' when exists(select 1 from business_inventory.opening_stock_batch_line l where l.tenant_id=$1 and l.legal_entity_id=$2 and l.batch_id=$3 and l.status='Posted') then 'PartiallyPosted' else 'Failed' end,updated_at=$4 where tenant_id=$1 and legal_entity_id=$2 and id=$3", connection, transaction))
        {
            update.Parameters.AddWithValue(tenant.Value);
            update.Parameters.AddWithValue(entity);
            update.Parameters.AddWithValue(batchId);
            update.Parameters.AddWithValue(DateTimeOffset.UtcNow);
            await update.ExecuteNonQueryAsync(cancellationToken);
        }

        var result = await ReadInTransactionAsync(connection, transaction, tenant, entity, batchId, false, cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return result;
    }

    private static async Task<OpeningStockBatchView> ReadInTransactionAsync(NpgsqlConnection connection,
        NpgsqlTransaction transaction, TenantId tenant, Guid entity, Guid batchId, bool replay, CancellationToken cancellationToken)
    {
        string status;
        await using (var command = new NpgsqlCommand("select status from business_inventory.opening_stock_batch where tenant_id=$1 and legal_entity_id=$2 and id=$3", connection, transaction))
        {
            command.Parameters.AddWithValue(tenant.Value);
            command.Parameters.AddWithValue(entity);
            command.Parameters.AddWithValue(batchId);
            status = (string?)await command.ExecuteScalarAsync(cancellationToken)
                ?? throw new InventoryException("inventory.opening_batch_not_found");
        }
        var lines = new List<OpeningStockBatchLineView>();
        await using (var command = new NpgsqlCommand("select id,external_line_identity,line_number,status,operation_id,error_code,request_hash,legacy_reference,request_payload from business_inventory.opening_stock_batch_line where tenant_id=$1 and legal_entity_id=$2 and batch_id=$3 order by line_number", connection, transaction))
        {
            command.Parameters.AddWithValue(tenant.Value);
            command.Parameters.AddWithValue(entity);
            command.Parameters.AddWithValue(batchId);
            await using var reader = await command.ExecuteReaderAsync(cancellationToken);
            while (await reader.ReadAsync(cancellationToken))
            {
                var movement = JsonSerializer.Deserialize<ConfirmStockMovementRequest>(reader.GetString(8));
                lines.Add(new(reader.GetGuid(0), reader.GetString(1), reader.GetInt32(2), reader.GetString(3),
                    reader.IsDBNull(4) ? null : reader.GetGuid(4), reader.IsDBNull(5) ? null : reader.GetString(5), reader.GetString(6).Trim(),
                    reader.IsDBNull(7) ? null : reader.GetString(7), movement?.ProjectId));
            }
        }
        return new(batchId, entity, status, lines.Count, lines.Count(line => line.Status == "Posted"),
            lines.Count(line => line.Status == "Failed"), lines, replay);
    }

    private static void ValidateRequest(CreateOpeningStockBatchRequest request)
    {
        if (string.IsNullOrWhiteSpace(request.IdempotencyKey) || request.IdempotencyKey.Length > 200
            || request.Lines is null || request.Lines.Count is < 1 or > MaximumBatchLines)
            throw new InventoryException("inventory.opening_batch_request_invalid");
        if (request.Lines.Any(line => string.IsNullOrWhiteSpace(line.ExternalLineIdentity)
                || line.ExternalLineIdentity.Trim().Length > 120 || line.Movement is null
                || line.LegacyReference?.Trim().Length > 200
                || line.Movement.EnteredQuantity <= 0m)
            || request.Lines.Select(line => line.ExternalLineIdentity.Trim()).Distinct(StringComparer.Ordinal).Count() != request.Lines.Count)
            throw new InventoryException("inventory.opening_batch_line_invalid");
    }

    private static string LineCommandIdentity(Guid batchId, string externalIdentity) =>
        $"opening:{batchId:N}:{Hash(externalIdentity)}";

    private static string Hash<T>(T value) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(JsonSerializer.Serialize(value)))).ToLowerInvariant();

    private static async Task SetTenantAsync(NpgsqlConnection connection, NpgsqlTransaction transaction, TenantId tenant,
        CancellationToken cancellationToken)
    {
        await using var command = new NpgsqlCommand("select set_config('app.tenant_id',$1,true)", connection, transaction);
        command.Parameters.AddWithValue(tenant.Value.ToString("D"));
        await command.ExecuteNonQueryAsync(cancellationToken);
    }
}
