using System.Text.Json;
using System.Security.Cryptography;
using System.Text;
using Npgsql;
using Shared.Primitives.Identifiers;
using Core.Entitlements;
using Core.Services;

namespace Core.Modules;

public sealed record ModuleLifecycleCommandResult(Guid OperationId, Guid ModuleInstanceId, string OperationStatus, string OperationStep, string ModuleStatus, long ModuleVersion, int AttemptCount, string? ErrorCode);
public sealed record ModuleInstanceRequest(string ModuleId, string ScopeType, Guid? ScopeId);

/// <summary>Durable, tenant-scoped command boundary for module activation and go-live.</summary>
public sealed class NpgsqlModuleLifecycleCommandService(
    NpgsqlDataSource dataSource,
    ModuleLifecycleService lifecycle,
    IModuleRegistry registry,
    IEntitlementSnapshotStore entitlements,
    IEntitlementVerifier entitlementVerifier)
{
    public Task<ModuleLifecycleCommandResult> ActivateAsync(TenantId tenantId, Guid moduleInstanceId, Guid actorId, Guid membershipId, string idempotencyKey, JsonElement? requestPayload = null, CancellationToken cancellationToken = default)
        => ExecuteAsync(tenantId, moduleInstanceId, actorId, membershipId, idempotencyKey, requestPayload, completeGoLive: false, cancellationToken);

    public Task<ModuleLifecycleCommandResult> GoLiveAsync(TenantId tenantId, Guid moduleInstanceId, Guid actorId, Guid membershipId, string idempotencyKey, JsonElement? requestPayload = null, CancellationToken cancellationToken = default)
        => ExecuteAsync(tenantId, moduleInstanceId, actorId, membershipId, idempotencyKey, requestPayload, completeGoLive: true, cancellationToken);

    public async Task<ModuleLifecycleCommandResult> RequestInstanceAsync(TenantId tenantId, Guid actorId, Guid membershipId, string idempotencyKey, ModuleInstanceRequest request, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(idempotencyKey) || idempotencyKey.Length > 128) throw new ArgumentException("module.instance_idempotency_key_invalid");
        if (string.IsNullOrWhiteSpace(request.ModuleId)) throw new ArgumentException("module.id_required");
        var manifest = registry.Find(request.ModuleId.Trim());
        if (!manifest.Purchasable) throw new InvalidOperationException("module.not_purchasable");
        if (!string.Equals(manifest.Scope, request.ScopeType, StringComparison.Ordinal) || request.ScopeType is not ("tenant" or "legal_entity")
            || (request.ScopeType == "tenant" && request.ScopeId is not null) || (request.ScopeType == "legal_entity" && request.ScopeId is null))
            throw new ArgumentException("module.scope_invalid");

        var snapshot = await entitlements.LoadLatestAsync(tenantId, cancellationToken);
        if (manifest.Purchasable && (snapshot is null || !entitlementVerifier.Verify(snapshot) || !snapshot.Modules.Contains(manifest.Id, StringComparer.OrdinalIgnoreCase)))
            throw new InvalidOperationException("module.not_entitled");
        foreach (var dependencyId in manifest.Dependencies.Hard)
        {
            var dependency = registry.Find(dependencyId);
            if (dependency.Purchasable && (snapshot is null || !entitlementVerifier.Verify(snapshot) || !snapshot.Modules.Contains(dependency.Id, StringComparer.OrdinalIgnoreCase)))
                throw new InvalidOperationException($"module.dependency_not_entitled:{dependency.Id}");
        }

        var canonicalRequest = JsonSerializer.Serialize(new { moduleId = manifest.Id, request.ScopeType, request.ScopeId, manifestVersion = manifest.Version });
        var requestHash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(canonicalRequest))).ToLowerInvariant();
        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        await using var transaction = await connection.BeginTransactionAsync(cancellationToken);
        await SetTenantAsync(connection, transaction, tenantId, cancellationToken);
        await using (var keyLock = new NpgsqlCommand("select pg_advisory_xact_lock(hashtextextended($1, 0))", connection, transaction))
        {
            keyLock.Parameters.AddWithValue($"module-instance-request:{tenantId.Value:D}:{idempotencyKey}");
            await keyLock.ExecuteNonQueryAsync(cancellationToken);
        }

        await using (var existing = new NpgsqlCommand("select id,module_instance_id,operation_type,request_hash,result_json::text from platform.module_operation where tenant_id=$1 and idempotency_key=$2 for update", connection, transaction))
        {
            existing.Parameters.AddWithValue(tenantId.Value); existing.Parameters.AddWithValue(idempotencyKey.Trim());
            await using var reader = await existing.ExecuteReaderAsync(cancellationToken);
            if (await reader.ReadAsync(cancellationToken))
            {
                var operationId = reader.GetGuid(0); var instanceId = reader.GetGuid(1); var operationType = reader.GetString(2); var storedHash = reader.GetString(3);
                var resultJson = reader.IsDBNull(4) ? null : reader.GetString(4);
                await reader.DisposeAsync();
                if (operationType != "instance_request" || !string.Equals(storedHash, requestHash, StringComparison.Ordinal))
                    throw new InvalidOperationException("module.operation_idempotency_conflict");
                if (resultJson is null) throw new InvalidOperationException("module.operation_result_missing");
                var result = JsonSerializer.Deserialize<ModuleLifecycleCommandResult>(resultJson) ?? throw new InvalidOperationException("module.operation_result_invalid");
                if (result.OperationId != operationId || result.ModuleInstanceId != instanceId) throw new InvalidOperationException("module.operation_result_invalid");
                await transaction.CommitAsync(cancellationToken);
                return result;
            }
        }

        if (request.ScopeType == "legal_entity")
        {
            await using var entity = new NpgsqlCommand("select exists(select 1 from platform.legal_entity where tenant_id=$1 and id=$2)", connection, transaction);
            entity.Parameters.AddWithValue(tenantId.Value); entity.Parameters.AddWithValue(request.ScopeId!.Value);
            if (!(bool)(await entity.ExecuteScalarAsync(cancellationToken) ?? false)) throw new KeyNotFoundException("module.scope_not_found");
        }

        Guid moduleInstanceId; string moduleStatus; long moduleVersion;
        await using (var create = new NpgsqlCommand("insert into platform.module_instance(id,tenant_id,module_id,scope_type,scope_id,status,manifest_version,version) values($1,$2,$3,$4,$5,'Requested',$6,1) on conflict do nothing returning id,status,version", connection, transaction))
        {
            create.Parameters.AddWithValue(Guid.CreateVersion7()); create.Parameters.AddWithValue(tenantId.Value); create.Parameters.AddWithValue(manifest.Id);
            create.Parameters.AddWithValue(request.ScopeType); create.Parameters.AddWithValue((object?)request.ScopeId ?? DBNull.Value); create.Parameters.AddWithValue(manifest.Version);
            await using var reader = await create.ExecuteReaderAsync(cancellationToken);
            if (await reader.ReadAsync(cancellationToken))
            { moduleInstanceId = reader.GetGuid(0); moduleStatus = reader.GetString(1); moduleVersion = reader.GetInt64(2); }
            else
            {
                await reader.DisposeAsync();
                const string findSql = "select id,status,version from platform.module_instance where tenant_id=$1 and module_id=$2 and scope_type=$3 and scope_id is not distinct from $4";
                await using var find = new NpgsqlCommand(findSql, connection, transaction);
                find.Parameters.AddWithValue(tenantId.Value); find.Parameters.AddWithValue(manifest.Id); find.Parameters.AddWithValue(request.ScopeType); find.Parameters.AddWithValue((object?)request.ScopeId ?? DBNull.Value);
                await using var found = await find.ExecuteReaderAsync(cancellationToken);
                if (!await found.ReadAsync(cancellationToken)) throw new InvalidOperationException("module.instance_request_conflict");
                moduleInstanceId = found.GetGuid(0); moduleStatus = found.GetString(1); moduleVersion = found.GetInt64(2);
            }
        }

        var resultValue = new ModuleLifecycleCommandResult(Guid.CreateVersion7(), moduleInstanceId, "Completed", "completed", moduleStatus, moduleVersion, 1, null);
        var resultJsonValue = JsonSerializer.Serialize(resultValue);
        await using (var operation = new NpgsqlCommand("insert into platform.module_operation(id,tenant_id,module_instance_id,operation_type,status,requested_by,idempotency_key,started_at,completed_at,operation_step,attempt_count,updated_at,request_hash,expected_entitlement_version,result_json) values($1,$2,$3,'instance_request','Completed',$4,$5,now(),now(),'completed',1,now(),$6,$7,$8::jsonb)", connection, transaction))
        {
            operation.Parameters.AddWithValue(resultValue.OperationId); operation.Parameters.AddWithValue(tenantId.Value); operation.Parameters.AddWithValue(moduleInstanceId);
            operation.Parameters.AddWithValue(actorId); operation.Parameters.AddWithValue(idempotencyKey.Trim()); operation.Parameters.AddWithValue(requestHash);
            operation.Parameters.AddWithValue((object?)snapshot?.SnapshotVersion ?? DBNull.Value); operation.Parameters.AddWithValue(resultJsonValue);
            await operation.ExecuteNonQueryAsync(cancellationToken);
        }
        var audit = new AuditEntry(Guid.CreateVersion7(), tenantId, request.ScopeType == "legal_entity" ? request.ScopeId : null, null, "user", actorId, membershipId,
            "platform-kernel", "module_instance_requested", "module_instance", moduleInstanceId, null, resultJsonValue, null, "api", resultValue.OperationId, null, DateTimeOffset.UtcNow, null);
        await NpgsqlAuditWriter.WriteAsync(connection, transaction, audit, cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return resultValue;
    }

    private async Task<ModuleLifecycleCommandResult> ExecuteAsync(TenantId tenantId, Guid moduleInstanceId, Guid actorId, Guid membershipId, string idempotencyKey, JsonElement? requestPayload, bool completeGoLive, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(idempotencyKey) || idempotencyKey.Length > 128) throw new ArgumentException("module.operation_idempotency_key_invalid");
        var (instance, dependencies) = await LoadScopedStateAsync(tenantId, moduleInstanceId, cancellationToken);
        var manifest = registry.Find(instance.ModuleId);
        var snapshot = await entitlements.LoadLatestAsync(tenantId, cancellationToken);
        EnsureEntitled(manifest, snapshot, entitlementVerifier, completeGoLive ? "module.go_live_not_entitled" : "module.not_entitled");
        var operationType = completeGoLive ? "go_live" : "activate";
        var requestHash = ComputeRequestHash(tenantId, instance, manifest, actorId, membershipId, requestPayload, completeGoLive);
        var operation = await LoadOrCreateOperationAsync(tenantId, instance, actorId, membershipId, operationType, idempotencyKey, requestHash, snapshot?.SnapshotVersion, cancellationToken);
        if (operation.Result is not null) return operation.Result;
        if (completeGoLive && (!manifest.Lifecycle.SupportsGoLive || instance.Status != ModuleInstanceStatus.AwaitingGoLive))
            throw new InvalidOperationException("module.go_live_not_pending");
        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        var lockKey = $"{tenantId.Value:D}:{moduleInstanceId:D}";
        await using (var lockCommand = new NpgsqlCommand("select pg_try_advisory_lock(hashtextextended($1, 0))", connection))
        {
            lockCommand.Parameters.AddWithValue(lockKey);
            if (!(bool)(await lockCommand.ExecuteScalarAsync(cancellationToken) ?? false)) throw new InvalidOperationException("module.operation_in_progress");
        }

        var claimed = false;
        try
        {
            operation = await ClaimAsync(connection, tenantId, moduleInstanceId, actorId, idempotencyKey, operation, cancellationToken);
            claimed = true;
            (instance, dependencies) = await LoadScopedStateAsync(tenantId, moduleInstanceId, cancellationToken);
            manifest = registry.Find(instance.ModuleId);
            var operationContext = new ModuleLifecycleOperationContext(operation.Id, idempotencyKey);
            Task PersistProgress(ModuleInstanceStatus status, CancellationToken token) => PersistProgressAsync(connection, tenantId, instance, operation, status, token);
            var progress = new ModuleLifecycleOperationProgress(operation.Step, operation.LeaseEpoch);
            var activated = await lifecycle.ActivateDurableAsync(instance, true, operationContext, dependencies, PersistProgress, progress, cancellationToken);
            if (completeGoLive)
            {
                if (!manifest.Lifecycle.SupportsGoLive || activated.Status != ModuleInstanceStatus.AwaitingGoLive)
                    throw new InvalidOperationException("module.go_live_not_pending");
                activated = await lifecycle.CompleteGoLiveDurableAsync(activated, operationContext, PersistProgress, cancellationToken);
            }

            return await PersistOutcomeAsync(connection, tenantId, instance, activated, operation, actorId, membershipId, manifest, cancellationToken);
        }
        catch (Exception exception)
        {
            if (claimed && !string.Equals(exception.Message, "module.operation_fenced", StringComparison.Ordinal)) await PersistFailureAsync(connection, tenantId, instance, operation, actorId, membershipId, exception, CancellationToken.None);
            throw;
        }
        finally
        {
            await using var unlock = new NpgsqlCommand("select pg_advisory_unlock(hashtextextended($1, 0))", connection);
            unlock.Parameters.AddWithValue(lockKey);
            await unlock.ExecuteNonQueryAsync(CancellationToken.None);
        }
    }

    private static void EnsureEntitled(ModuleManifest manifest, EntitlementSnapshot? snapshot, IEntitlementVerifier verifier, string error)
    {
        if (manifest.Purchasable && (snapshot is null || !verifier.Verify(snapshot) || !snapshot.Modules.Contains(manifest.Id, StringComparer.OrdinalIgnoreCase)))
            throw new InvalidOperationException(error);
    }

    private async Task<(ModuleInstance Instance, IReadOnlyCollection<ModuleInstance> Dependencies)> LoadScopedStateAsync(TenantId tenantId, Guid instanceId, CancellationToken cancellationToken)
    {
        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        await using var transaction = await connection.BeginTransactionAsync(cancellationToken);
        await SetTenantAsync(connection, transaction, tenantId, cancellationToken);
        const string sql = "select id, tenant_id, module_id, scope_type, scope_id, status, version from platform.module_instance where tenant_id=$1 and id=$2";
        ModuleInstance instance;
        await using (var command = new NpgsqlCommand(sql, connection, transaction))
        {
            command.Parameters.AddWithValue(tenantId.Value); command.Parameters.AddWithValue(instanceId);
            await using var reader = await command.ExecuteReaderAsync(System.Data.CommandBehavior.SingleRow, cancellationToken);
            if (!await reader.ReadAsync(cancellationToken)) throw new KeyNotFoundException("module.instance_not_found");
            instance = ReadInstance(reader);
        }
        if (instance.ScopeType == "legal_entity" &&
            (!Guid.TryParse(instance.ScopeId, out var legalEntityId) ||
             !await ScopeExistsAsync(connection, transaction, tenantId, legalEntityId, cancellationToken)))
        {
            throw new InvalidOperationException("module.invalid_scope");
        }
        var target = registry.Find(instance.ModuleId);
        var required = target.Dependencies.Hard.ToHashSet(StringComparer.OrdinalIgnoreCase);
        var dependencies = new List<ModuleInstance>();
        if (required.Count != 0)
        {
            const string dependencySql = "select id, tenant_id, module_id, scope_type, scope_id, status, version from platform.module_instance where tenant_id=$1 and module_id = any($2) and (scope_type='tenant' or (scope_type='legal_entity' and scope_id=$3)) order by module_id, case when scope_type='legal_entity' then 0 else 1 end";
            await using var command = new NpgsqlCommand(dependencySql, connection, transaction);
            command.Parameters.AddWithValue(tenantId.Value); command.Parameters.AddWithValue(required.ToArray());
            command.Parameters.AddWithValue(NpgsqlTypes.NpgsqlDbType.Uuid,
                instance.ScopeType.Equals("legal_entity", StringComparison.OrdinalIgnoreCase) && Guid.TryParse(instance.ScopeId, out var scopeId)
                    ? scopeId
                    : DBNull.Value);
            await using var reader = await command.ExecuteReaderAsync(cancellationToken);
            while (await reader.ReadAsync(cancellationToken)) dependencies.Add(ReadInstance(reader));
        }
        await transaction.CommitAsync(cancellationToken);
        return (instance, dependencies);
    }

    private async Task<DurableOperation> LoadOrCreateOperationAsync(TenantId tenantId, ModuleInstance instance, Guid actorId, Guid membershipId, string operationType, string idempotencyKey, string requestHash, long? entitlementVersion, CancellationToken cancellationToken)
    {
        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        await using var transaction = await connection.BeginTransactionAsync(cancellationToken);
        await SetTenantAsync(connection, transaction, tenantId, cancellationToken);
        var id = Guid.CreateVersion7();
        await using (var insert = new NpgsqlCommand("insert into platform.module_operation (id, tenant_id, module_instance_id, operation_type, status, requested_by, idempotency_key, started_at, operation_step, attempt_count, updated_at, request_hash, expected_entitlement_version) values ($1,$2,$3,$4,'Requested',$5,$6,now(),'requested',0,now(),$7,$8) on conflict (tenant_id,idempotency_key) do nothing", connection, transaction))
        {
            insert.Parameters.AddWithValue(id); insert.Parameters.AddWithValue(tenantId.Value); insert.Parameters.AddWithValue(Guid.Parse(instance.Id)); insert.Parameters.AddWithValue(operationType); insert.Parameters.AddWithValue(actorId); insert.Parameters.AddWithValue(idempotencyKey); insert.Parameters.AddWithValue(requestHash); insert.Parameters.AddWithValue((object?)entitlementVersion ?? DBNull.Value);
            await insert.ExecuteNonQueryAsync(cancellationToken);
        }
        const string select = "select id,module_instance_id,operation_type,status,requested_by,operation_step,attempt_count,error_code,request_hash,coalesce(lease_epoch,0),result_json,expected_entitlement_version from platform.module_operation where tenant_id=$1 and idempotency_key=$2 for update";
        await using var command = new NpgsqlCommand(select, connection, transaction);
        command.Parameters.AddWithValue(tenantId.Value); command.Parameters.AddWithValue(idempotencyKey);
        await using var reader = await command.ExecuteReaderAsync(System.Data.CommandBehavior.SingleRow, cancellationToken);
        if (!await reader.ReadAsync(cancellationToken)) throw new InvalidOperationException("module.operation_unavailable");
        var operation = new DurableOperation(reader.GetGuid(0), reader.GetGuid(1), reader.GetString(2), reader.GetString(3), reader.GetGuid(4), reader.GetString(5), reader.GetInt32(6), reader.IsDBNull(7) ? null : reader.GetString(7), reader.GetString(8), reader.GetInt64(9), reader.IsDBNull(11) ? null : reader.GetInt64(11));
        await reader.DisposeAsync();
        if (operation.ModuleInstanceId != Guid.Parse(instance.Id) || operation.RequestedBy != actorId || operation.OperationType != operationType || !string.Equals(operation.RequestHash, requestHash, StringComparison.Ordinal)) throw new InvalidOperationException("module.operation_idempotency_conflict");
        if (operation.Status is "Completed" or "AwaitingGoLive")
        {
            var result = await LoadCompletedResultAsync(connection, transaction, tenantId, operation, cancellationToken);
            await transaction.CommitAsync(cancellationToken);
            return operation with { Result = result };
        }
        await transaction.CommitAsync(cancellationToken);
        return operation;
    }

    private static async Task<DurableOperation> ClaimAsync(NpgsqlConnection connection, TenantId tenantId, Guid instanceId, Guid actorId, string idempotencyKey, DurableOperation operation, CancellationToken cancellationToken)
    {
        await using var transaction = await connection.BeginTransactionAsync(cancellationToken);
        await SetTenantAsync(connection, transaction, tenantId, cancellationToken);
        await using (var current = new NpgsqlCommand("select status, lease_until from platform.module_operation where tenant_id=$1 and id=$2 for update", connection, transaction))
        {
            current.Parameters.AddWithValue(tenantId.Value); current.Parameters.AddWithValue(operation.Id);
            await using var reader = await current.ExecuteReaderAsync(System.Data.CommandBehavior.SingleRow, cancellationToken);
            if (!await reader.ReadAsync(cancellationToken)) throw new InvalidOperationException("module.operation_unavailable");
            var status = reader.GetString(0);
            var leaseUntil = reader.IsDBNull(1) ? (DateTimeOffset?)null : reader.GetFieldValue<DateTimeOffset>(1);
            if (status is ("Completed" or "AwaitingGoLive") && leaseUntil is null)
                throw new InvalidOperationException("module.operation_idempotency_conflict");
            if (status is "Running" or "AwaitingGoLive" && leaseUntil > DateTimeOffset.UtcNow)
                throw new InvalidOperationException("module.operation_in_progress");
        }
        await using (var update = new NpgsqlCommand("update platform.module_operation set status='Running', lease_until=now()+interval '5 minutes', lease_epoch=coalesce(lease_epoch,0)+1, attempt_count=attempt_count+1, updated_at=now() where tenant_id=$1 and id=$2 and requested_by=$3 and idempotency_key=$4 and status <> 'Completed'", connection, transaction))
        {
            update.Parameters.AddWithValue(tenantId.Value); update.Parameters.AddWithValue(operation.Id); update.Parameters.AddWithValue(actorId); update.Parameters.AddWithValue(idempotencyKey);
            if (await update.ExecuteNonQueryAsync(cancellationToken) != 1) throw new InvalidOperationException("module.operation_idempotency_conflict");
        }
        long leaseEpoch;
        await using (var epoch = new NpgsqlCommand("select lease_epoch from platform.module_operation where tenant_id=$1 and id=$2", connection, transaction))
        {
            epoch.Parameters.AddWithValue(tenantId.Value); epoch.Parameters.AddWithValue(operation.Id);
            leaseEpoch = (long)(await epoch.ExecuteScalarAsync(cancellationToken) ?? 0L);
        }
        await transaction.CommitAsync(cancellationToken);
        return operation with { LeaseEpoch = leaseEpoch, Status = "Running", AttemptCount = operation.AttemptCount + 1 };
    }

    private static async Task PersistProgressAsync(NpgsqlConnection connection, TenantId tenantId, ModuleInstance instance, DurableOperation operation, ModuleInstanceStatus status, CancellationToken cancellationToken)
    {
        await using var transaction = await connection.BeginTransactionAsync(cancellationToken);
        await SetTenantAsync(connection, transaction, tenantId, cancellationToken);
        var step = status switch
        {
            ModuleInstanceStatus.Validating => "validating",
            ModuleInstanceStatus.Provisioning => "provisioning",
            ModuleInstanceStatus.AwaitingGoLive => "awaiting_go_live",
            ModuleInstanceStatus.Active => "active",
            _ => "running"
        };
        if (status != ModuleInstanceStatus.Active)
        {
            await using var updateInstance = new NpgsqlCommand("update platform.module_instance set version=version + case when status is distinct from $3 then 1 else 0 end, status=$3 where tenant_id=$1 and id=$2 and exists (select 1 from platform.module_operation where tenant_id=$1 and id=$4 and lease_epoch=$5 and status='Running')", connection, transaction);
            updateInstance.Parameters.AddWithValue(tenantId.Value); updateInstance.Parameters.AddWithValue(Guid.Parse(instance.Id)); updateInstance.Parameters.AddWithValue(status.ToString()); updateInstance.Parameters.AddWithValue(operation.Id); updateInstance.Parameters.AddWithValue(operation.LeaseEpoch);
            if (await updateInstance.ExecuteNonQueryAsync(cancellationToken) != 1) throw new InvalidOperationException("module.operation_fenced");
        }
        await using (var updateOperation = new NpgsqlCommand("update platform.module_operation set status='Running',operation_step=$3,lease_until=now()+interval '5 minutes',updated_at=now() where tenant_id=$1 and id=$2 and lease_epoch=$4 and status='Running'", connection, transaction))
        {
            updateOperation.Parameters.AddWithValue(tenantId.Value); updateOperation.Parameters.AddWithValue(operation.Id); updateOperation.Parameters.AddWithValue(step); updateOperation.Parameters.AddWithValue(operation.LeaseEpoch);
            if (await updateOperation.ExecuteNonQueryAsync(cancellationToken) != 1) throw new InvalidOperationException("module.operation_fenced");
        }
        await transaction.CommitAsync(cancellationToken);
    }

    private async Task<ModuleLifecycleCommandResult> PersistOutcomeAsync(NpgsqlConnection connection, TenantId tenantId, ModuleInstance original, ModuleInstance current, DurableOperation operation, Guid actorId, Guid membershipId, ModuleManifest manifest, CancellationToken cancellationToken)
    {
        var status = current.Status == ModuleInstanceStatus.AwaitingGoLive ? "AwaitingGoLive" : "Completed";
        var step = current.Status == ModuleInstanceStatus.AwaitingGoLive ? "awaiting_go_live" : "completed";
        var result = new ModuleLifecycleCommandResult(operation.Id, Guid.Parse(current.Id), status, step, current.Status.ToString(), current.Version, operation.AttemptCount, null);
        await using var transaction = await connection.BeginTransactionAsync(System.Data.IsolationLevel.Serializable, cancellationToken);
        await SetTenantAsync(connection, transaction, tenantId, cancellationToken);
        if (manifest.Purchasable)
            await EnsureCurrentEntitlementAsync(connection, transaction, tenantId, manifest.Id, operation.ExpectedEntitlementVersion, cancellationToken);
        await using (var updateInstance = new NpgsqlCommand("update platform.module_instance set status=$3, version=$4, activated_at=case when $3='Active' then coalesce(activated_at,now()) else activated_at end, go_live_at=case when $3='Active' and $5 then coalesce(go_live_at,now()) else go_live_at end where tenant_id=$1 and id=$2 and exists (select 1 from platform.module_operation where tenant_id=$1 and id=$6 and lease_epoch=$7 and status='Running')", connection, transaction))
        {
            updateInstance.Parameters.AddWithValue(tenantId.Value); updateInstance.Parameters.AddWithValue(Guid.Parse(current.Id)); updateInstance.Parameters.AddWithValue(current.Status.ToString()); updateInstance.Parameters.AddWithValue(current.Version); updateInstance.Parameters.AddWithValue(current.Status == ModuleInstanceStatus.Active && manifest.Lifecycle.SupportsGoLive); updateInstance.Parameters.AddWithValue(operation.Id); updateInstance.Parameters.AddWithValue(operation.LeaseEpoch);
            if (await updateInstance.ExecuteNonQueryAsync(cancellationToken) != 1) throw new InvalidOperationException("module.operation_fenced");
        }
        await using (var updateOperation = new NpgsqlCommand("update platform.module_operation set status=$3, operation_step=$4, completed_at=case when $3='Completed' then now() else null end, lease_until=null, result_json=$5::jsonb, updated_at=now() where tenant_id=$1 and id=$2 and lease_epoch=$6 and status='Running'", connection, transaction))
        {
            updateOperation.Parameters.AddWithValue(tenantId.Value); updateOperation.Parameters.AddWithValue(operation.Id); updateOperation.Parameters.AddWithValue(status); updateOperation.Parameters.AddWithValue(step); updateOperation.Parameters.AddWithValue(JsonSerializer.Serialize(result)); updateOperation.Parameters.AddWithValue(operation.LeaseEpoch);
            if (await updateOperation.ExecuteNonQueryAsync(cancellationToken) != 1) throw new InvalidOperationException("module.operation_fenced");
        }
        var action = current.Status == ModuleInstanceStatus.AwaitingGoLive ? "activate" : manifest.Lifecycle.SupportsGoLive ? "go_live" : "activate";
        await NpgsqlAuditWriter.WriteAsync(connection, transaction, BuildAudit(tenantId, Guid.Parse(current.Id), actorId, membershipId, action, original.Status.ToString(), current.Status.ToString(), operation.Id, operation.AttemptCount, null), cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return result;
    }

    private async Task EnsureCurrentEntitlementAsync(NpgsqlConnection connection, NpgsqlTransaction transaction, TenantId tenantId, string moduleId, long? expectedVersion, CancellationToken cancellationToken)
    {
        const string sql = "select snapshot_version,issued_at,valid_until,key_id,modules::text,features::text,limits::text,signature from platform.entitlement_snapshot where tenant_id=$1 order by snapshot_version desc limit 1 for share";
        await using var command = new NpgsqlCommand(sql, connection, transaction);
        command.Parameters.AddWithValue(tenantId.Value);
        await using var reader = await command.ExecuteReaderAsync(System.Data.CommandBehavior.SingleRow, cancellationToken);
        if (!await reader.ReadAsync(cancellationToken)) throw new InvalidOperationException("module.entitlement_changed_during_activation");
        var snapshot = new EntitlementSnapshot(tenantId, reader.GetInt64(0), reader.GetFieldValue<DateTimeOffset>(1), reader.GetFieldValue<DateTimeOffset>(2), reader.GetString(3),
            (JsonSerializer.Deserialize<string[]>(reader.GetString(4)) ?? []).ToHashSet(StringComparer.Ordinal),
            (JsonSerializer.Deserialize<string[]>(reader.GetString(5)) ?? []).ToHashSet(StringComparer.Ordinal),
            JsonSerializer.Deserialize<Dictionary<string, long>>(reader.GetString(6)) ?? [], reader.GetString(7));
        await reader.DisposeAsync();
        if (expectedVersion is null || snapshot.SnapshotVersion != expectedVersion.Value
            || !entitlementVerifier.Verify(snapshot) || !snapshot.Modules.Contains(moduleId, StringComparer.OrdinalIgnoreCase))
            throw new InvalidOperationException("module.entitlement_changed_during_activation");
    }

    private static async Task PersistFailureAsync(NpgsqlConnection connection, TenantId tenantId, ModuleInstance instance, DurableOperation operation, Guid actorId, Guid membershipId, Exception exception, CancellationToken cancellationToken)
    {
        var code = exception is InvalidOperationException or ArgumentException or KeyNotFoundException ? exception.Message.Split(':')[0] : "module.operation_failed";
        var retryable = exception is OperationCanceledException || code is "module.operation_in_progress" or "module.operation_fenced" or "module.operation_unavailable";
        await using var transaction = await connection.BeginTransactionAsync(cancellationToken);
        await SetTenantAsync(connection, transaction, tenantId, cancellationToken);
        if (!retryable)
        {
            await using var updateInstance = new NpgsqlCommand("update platform.module_instance set status='Failed',version=version+1 where tenant_id=$1 and id=$2 and status in ('Validating','Provisioning','AwaitingGoLive')", connection, transaction);
            updateInstance.Parameters.AddWithValue(tenantId.Value); updateInstance.Parameters.AddWithValue(Guid.Parse(instance.Id));
            await updateInstance.ExecuteNonQueryAsync(cancellationToken);
        }
        var operationStatus = retryable ? "Retryable" : "Failed";
        await using (var update = new NpgsqlCommand("update platform.module_operation set status=$3,operation_step=case when $3='Retryable' then operation_step else 'failed' end,error_code=$4,error_details_ref=null,lease_until=null,updated_at=now() where tenant_id=$1 and id=$2 and lease_epoch=$5 and status='Running'", connection, transaction))
        {
            update.Parameters.AddWithValue(tenantId.Value); update.Parameters.AddWithValue(operation.Id); update.Parameters.AddWithValue(operationStatus); update.Parameters.AddWithValue(code); update.Parameters.AddWithValue(operation.LeaseEpoch);
            if (await update.ExecuteNonQueryAsync(cancellationToken) != 1) throw new InvalidOperationException("module.operation_fenced");
        }
        await NpgsqlAuditWriter.WriteAsync(connection, transaction, BuildAudit(tenantId, Guid.Parse(instance.Id), actorId, membershipId, retryable ? "operation_retryable" : "operation_failed", instance.Status.ToString(), code, operation.Id, operation.AttemptCount, code), cancellationToken);
        await transaction.CommitAsync(cancellationToken);
    }

    private static AuditEntry BuildAudit(TenantId tenant, Guid entityId, Guid actorId, Guid membershipId, string action, string before, string after, Guid operationId, int attemptCount, string? errorCode)
        => new(Guid.CreateVersion7(), tenant, null, null, "user", actorId, membershipId, "platform-kernel", action, "module_instance", entityId,
            JsonSerializer.Serialize(new { status = before }), JsonSerializer.Serialize(new { status = after }), null, "api", operationId, null, DateTimeOffset.UtcNow,
            JsonSerializer.Serialize(new { operationId, attemptCount, errorCode }));

    private static async Task<ModuleLifecycleCommandResult> LoadCompletedResultAsync(NpgsqlConnection connection, NpgsqlTransaction transaction, TenantId tenantId, DurableOperation operation, CancellationToken cancellationToken)
    {
        await using var command = new NpgsqlCommand("select result_json::text from platform.module_operation where tenant_id=$1 and id=$2", connection, transaction);
        command.Parameters.AddWithValue(tenantId.Value); command.Parameters.AddWithValue(operation.Id);
        var json = (string?)await command.ExecuteScalarAsync(cancellationToken);
        if (json is null) throw new InvalidOperationException("module.operation_result_missing");
        return JsonSerializer.Deserialize<ModuleLifecycleCommandResult>(json) ?? throw new InvalidOperationException("module.operation_result_invalid");
    }

    private static async Task<bool> ScopeExistsAsync(NpgsqlConnection connection, NpgsqlTransaction transaction, TenantId tenantId, Guid legalEntityId, CancellationToken cancellationToken)
    {
        await using var command = new NpgsqlCommand("select exists(select 1 from platform.legal_entity where tenant_id=$1 and id=$2)", connection, transaction);
        command.Parameters.AddWithValue(tenantId.Value); command.Parameters.AddWithValue(legalEntityId);
        return (bool)(await command.ExecuteScalarAsync(cancellationToken) ?? false);
    }

    private static ModuleInstance ReadInstance(NpgsqlDataReader reader)
        => new(reader.GetGuid(0).ToString("D"), reader.GetGuid(1).ToString("D"), reader.GetString(2), reader.GetString(3), reader.IsDBNull(4) ? null : reader.GetGuid(4).ToString("D"), Enum.Parse<ModuleInstanceStatus>(reader.GetString(5), ignoreCase: true), reader.GetInt64(6));

    private static async Task SetTenantAsync(NpgsqlConnection connection, NpgsqlTransaction transaction, TenantId tenantId, CancellationToken cancellationToken)
    {
        await using var command = new NpgsqlCommand("select set_config('app.tenant_id',$1,true)", connection, transaction);
        command.Parameters.AddWithValue(tenantId.Value.ToString("D"));
        await command.ExecuteNonQueryAsync(cancellationToken);
    }

    private static string ComputeRequestHash(TenantId tenantId, ModuleInstance instance, ModuleManifest manifest, Guid actorId, Guid membershipId, JsonElement? requestPayload, bool completeGoLive)
    {
        var payloadJson = requestPayload?.GetRawText() ?? "null";
        var payload = JsonSerializer.SerializeToUtf8Bytes(new
        {
            tenant = tenantId.Value,
            instance = instance.Id,
            module = instance.ModuleId,
            scopeType = instance.ScopeType,
            scopeId = instance.ScopeId,
            manifest = manifest.Version,
            actorId,
            membershipId,
            requestPayload = payloadJson,
            mode = completeGoLive ? "go_live" : "activate"
        });
        return Convert.ToHexString(SHA256.HashData(payload)).ToLowerInvariant();
    }

    private sealed record DurableOperation(Guid Id, Guid ModuleInstanceId, string OperationType, string Status, Guid RequestedBy, string Step, int AttemptCount, string? ErrorCode, string RequestHash, long LeaseEpoch, long? ExpectedEntitlementVersion, ModuleLifecycleCommandResult? Result = null);
}
