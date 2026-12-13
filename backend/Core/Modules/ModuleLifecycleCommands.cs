using System.Text.Json;
using Npgsql;
using Shared.Primitives.Identifiers;
using Core.Entitlements;
using Core.Services;

namespace Core.Modules;

public sealed record ModuleLifecycleCommandResult(Guid OperationId, Guid ModuleInstanceId, string OperationStatus, string OperationStep, string ModuleStatus, long ModuleVersion, int AttemptCount, string? ErrorCode);

/// <summary>Durable, tenant-scoped command boundary for module activation and go-live.</summary>
public sealed class NpgsqlModuleLifecycleCommandService(
    NpgsqlDataSource dataSource,
    ModuleLifecycleService lifecycle,
    IModuleRegistry registry,
    IEntitlementSnapshotStore entitlements,
    IEntitlementVerifier entitlementVerifier)
{
    public Task<ModuleLifecycleCommandResult> ActivateAsync(TenantId tenantId, Guid moduleInstanceId, Guid actorId, Guid membershipId, string idempotencyKey, CancellationToken cancellationToken = default)
        => ExecuteAsync(tenantId, moduleInstanceId, actorId, membershipId, idempotencyKey, completeGoLive: false, cancellationToken);

    public Task<ModuleLifecycleCommandResult> GoLiveAsync(TenantId tenantId, Guid moduleInstanceId, Guid actorId, Guid membershipId, string idempotencyKey, CancellationToken cancellationToken = default)
        => ExecuteAsync(tenantId, moduleInstanceId, actorId, membershipId, idempotencyKey, completeGoLive: true, cancellationToken);

    private async Task<ModuleLifecycleCommandResult> ExecuteAsync(TenantId tenantId, Guid moduleInstanceId, Guid actorId, Guid membershipId, string idempotencyKey, bool completeGoLive, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(idempotencyKey) || idempotencyKey.Length > 128) throw new ArgumentException("module.operation_idempotency_key_invalid");
        var (instance, dependencies) = await LoadScopedStateAsync(tenantId, moduleInstanceId, cancellationToken);
        var manifest = registry.Find(instance.ModuleId);
        var operation = await LoadOrCreateOperationAsync(tenantId, instance, actorId, idempotencyKey, cancellationToken);
        if (operation.Result is not null) return operation.Result;
        var snapshot = await entitlements.LoadLatestAsync(tenantId, cancellationToken);
        EnsureEntitled(manifest, snapshot, entitlementVerifier, completeGoLive ? "module.go_live_not_entitled" : "module.not_entitled");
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
            await ClaimAsync(connection, tenantId, moduleInstanceId, actorId, idempotencyKey, operation, cancellationToken);
            claimed = true;
            (instance, dependencies) = await LoadScopedStateAsync(tenantId, moduleInstanceId, cancellationToken);
            manifest = registry.Find(instance.ModuleId);
            var operationContext = new ModuleLifecycleOperationContext(operation.Id, idempotencyKey);
            Task PersistProgress(ModuleInstanceStatus status, CancellationToken token) => PersistProgressAsync(connection, tenantId, instance, operation, status, token);
            var activated = await lifecycle.ActivateDurableAsync(instance, true, operationContext, dependencies, PersistProgress, cancellationToken);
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
            if (claimed) await PersistFailureAsync(connection, tenantId, instance, operation, actorId, membershipId, exception, cancellationToken);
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
            command.Parameters.AddWithValue(tenantId.Value); command.Parameters.AddWithValue(required.ToArray()); command.Parameters.AddWithValue(NpgsqlTypes.NpgsqlDbType.Uuid, (object?)instance.ScopeId ?? DBNull.Value);
            await using var reader = await command.ExecuteReaderAsync(cancellationToken);
            while (await reader.ReadAsync(cancellationToken)) dependencies.Add(ReadInstance(reader));
        }
        await transaction.CommitAsync(cancellationToken);
        return (instance, dependencies);
    }

    private async Task<DurableOperation> LoadOrCreateOperationAsync(TenantId tenantId, ModuleInstance instance, Guid actorId, string idempotencyKey, CancellationToken cancellationToken)
    {
        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        await using var transaction = await connection.BeginTransactionAsync(cancellationToken);
        await SetTenantAsync(connection, transaction, tenantId, cancellationToken);
        var id = Guid.CreateVersion7();
        await using (var insert = new NpgsqlCommand("insert into platform.module_operation (id, tenant_id, module_instance_id, operation_type, status, requested_by, idempotency_key, started_at, operation_step, attempt_count, updated_at) values ($1,$2,$3,'activate','Requested',$4,$5,now(),'requested',0,now()) on conflict (tenant_id,idempotency_key) do nothing", connection, transaction))
        {
            insert.Parameters.AddWithValue(id); insert.Parameters.AddWithValue(tenantId.Value); insert.Parameters.AddWithValue(Guid.Parse(instance.Id)); insert.Parameters.AddWithValue(actorId); insert.Parameters.AddWithValue(idempotencyKey);
            await insert.ExecuteNonQueryAsync(cancellationToken);
        }
        const string select = "select id,module_instance_id,operation_type,status,requested_by,operation_step,attempt_count,error_code from platform.module_operation where tenant_id=$1 and idempotency_key=$2 for update";
        await using var command = new NpgsqlCommand(select, connection, transaction);
        command.Parameters.AddWithValue(tenantId.Value); command.Parameters.AddWithValue(idempotencyKey);
        await using var reader = await command.ExecuteReaderAsync(System.Data.CommandBehavior.SingleRow, cancellationToken);
        if (!await reader.ReadAsync(cancellationToken)) throw new InvalidOperationException("module.operation_unavailable");
        var operation = new DurableOperation(reader.GetGuid(0), reader.GetGuid(1), reader.GetString(2), reader.GetString(3), reader.GetGuid(4), reader.GetString(5), reader.GetInt32(6), reader.IsDBNull(7) ? null : reader.GetString(7));
        await reader.DisposeAsync();
        if (operation.ModuleInstanceId != Guid.Parse(instance.Id) || operation.RequestedBy != actorId || operation.OperationType != "activate") throw new InvalidOperationException("module.operation_idempotency_conflict");
        if (operation.Status == "Completed")
        {
            var result = await LoadCompletedResultAsync(connection, transaction, tenantId, operation, cancellationToken);
            await transaction.CommitAsync(cancellationToken);
            return operation with { Result = result };
        }
        await transaction.CommitAsync(cancellationToken);
        return operation;
    }

    private static async Task ClaimAsync(NpgsqlConnection connection, TenantId tenantId, Guid instanceId, Guid actorId, string idempotencyKey, DurableOperation operation, CancellationToken cancellationToken)
    {
        await using var transaction = await connection.BeginTransactionAsync(cancellationToken);
        await SetTenantAsync(connection, transaction, tenantId, cancellationToken);
        await using (var conflict = new NpgsqlCommand("select exists(select 1 from platform.module_operation where tenant_id=$1 and module_instance_id=$2 and id<>$3 and status in ('Running','AwaitingGoLive'))", connection, transaction))
        {
            conflict.Parameters.AddWithValue(tenantId.Value); conflict.Parameters.AddWithValue(instanceId); conflict.Parameters.AddWithValue(operation.Id);
            if ((bool)(await conflict.ExecuteScalarAsync(cancellationToken) ?? false)) throw new InvalidOperationException("module.operation_in_progress");
        }
        await using (var update = new NpgsqlCommand("update platform.module_operation set status='Running', lease_until=now()+interval '5 minutes', attempt_count=attempt_count+1, updated_at=now() where tenant_id=$1 and id=$2 and requested_by=$3 and idempotency_key=$4 and status <> 'Completed'", connection, transaction))
        {
            update.Parameters.AddWithValue(tenantId.Value); update.Parameters.AddWithValue(operation.Id); update.Parameters.AddWithValue(actorId); update.Parameters.AddWithValue(idempotencyKey);
            if (await update.ExecuteNonQueryAsync(cancellationToken) != 1) throw new InvalidOperationException("module.operation_idempotency_conflict");
        }
        await transaction.CommitAsync(cancellationToken);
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
            await using var updateInstance = new NpgsqlCommand("update platform.module_instance set version=version + case when status is distinct from $3 then 1 else 0 end, status=$3 where tenant_id=$1 and id=$2", connection, transaction);
            updateInstance.Parameters.AddWithValue(tenantId.Value); updateInstance.Parameters.AddWithValue(Guid.Parse(instance.Id)); updateInstance.Parameters.AddWithValue(status.ToString());
            await updateInstance.ExecuteNonQueryAsync(cancellationToken);
        }
        await using (var updateOperation = new NpgsqlCommand("update platform.module_operation set status=$3,operation_step=$4,lease_until=now()+interval '5 minutes',updated_at=now() where tenant_id=$1 and id=$2", connection, transaction))
        {
            updateOperation.Parameters.AddWithValue(tenantId.Value); updateOperation.Parameters.AddWithValue(operation.Id); updateOperation.Parameters.AddWithValue(status == ModuleInstanceStatus.AwaitingGoLive ? "AwaitingGoLive" : "Running"); updateOperation.Parameters.AddWithValue(step);
            await updateOperation.ExecuteNonQueryAsync(cancellationToken);
        }
        await transaction.CommitAsync(cancellationToken);
    }

    private async Task<ModuleLifecycleCommandResult> PersistOutcomeAsync(NpgsqlConnection connection, TenantId tenantId, ModuleInstance original, ModuleInstance current, DurableOperation operation, Guid actorId, Guid membershipId, ModuleManifest manifest, CancellationToken cancellationToken)
    {
        var status = current.Status == ModuleInstanceStatus.AwaitingGoLive ? "AwaitingGoLive" : "Completed";
        var step = current.Status == ModuleInstanceStatus.AwaitingGoLive ? "awaiting_go_live" : "completed";
        var result = new ModuleLifecycleCommandResult(operation.Id, Guid.Parse(current.Id), status, step, current.Status.ToString(), current.Version, operation.AttemptCount + 1, null);
        await using var transaction = await connection.BeginTransactionAsync(System.Data.IsolationLevel.Serializable, cancellationToken);
        await SetTenantAsync(connection, transaction, tenantId, cancellationToken);
        if (current.Status == ModuleInstanceStatus.Active && manifest.Purchasable)
            await EnsureCurrentEntitlementAsync(connection, transaction, tenantId, manifest.Id, cancellationToken);
        await using (var updateInstance = new NpgsqlCommand("update platform.module_instance set status=$3, version=$4, activated_at=case when $3='Active' then coalesce(activated_at,now()) else activated_at end, go_live_at=case when $3='Active' and $5 then coalesce(go_live_at,now()) else go_live_at end where tenant_id=$1 and id=$2", connection, transaction))
        {
            updateInstance.Parameters.AddWithValue(tenantId.Value); updateInstance.Parameters.AddWithValue(Guid.Parse(current.Id)); updateInstance.Parameters.AddWithValue(current.Status.ToString()); updateInstance.Parameters.AddWithValue(current.Version); updateInstance.Parameters.AddWithValue(current.Status == ModuleInstanceStatus.Active && manifest.Lifecycle.SupportsGoLive);
            if (await updateInstance.ExecuteNonQueryAsync(cancellationToken) != 1) throw new InvalidOperationException("module.instance_changed");
        }
        await using (var updateOperation = new NpgsqlCommand("update platform.module_operation set status=$3, operation_step=$4, completed_at=case when $3='Completed' then now() else null end, lease_until=null, result_json=$5::jsonb, updated_at=now() where tenant_id=$1 and id=$2", connection, transaction))
        {
            updateOperation.Parameters.AddWithValue(tenantId.Value); updateOperation.Parameters.AddWithValue(operation.Id); updateOperation.Parameters.AddWithValue(status); updateOperation.Parameters.AddWithValue(step); updateOperation.Parameters.AddWithValue(JsonSerializer.Serialize(result));
            await updateOperation.ExecuteNonQueryAsync(cancellationToken);
        }
        var action = current.Status == ModuleInstanceStatus.AwaitingGoLive ? "activate" : manifest.Lifecycle.SupportsGoLive ? "go_live" : "activate";
        await NpgsqlAuditWriter.WriteAsync(connection, transaction, BuildAudit(tenantId, Guid.Parse(current.Id), actorId, membershipId, action, original.Status.ToString(), current.Status.ToString(), operation.Id, operation.AttemptCount + 1, null), cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return result;
    }

    private async Task EnsureCurrentEntitlementAsync(NpgsqlConnection connection, NpgsqlTransaction transaction, TenantId tenantId, string moduleId, CancellationToken cancellationToken)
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
        if (!entitlementVerifier.Verify(snapshot) || !snapshot.Modules.Contains(moduleId, StringComparer.OrdinalIgnoreCase))
            throw new InvalidOperationException("module.entitlement_changed_during_activation");
    }

    private static async Task PersistFailureAsync(NpgsqlConnection connection, TenantId tenantId, ModuleInstance instance, DurableOperation operation, Guid actorId, Guid membershipId, Exception exception, CancellationToken cancellationToken)
    {
        var code = exception is InvalidOperationException or ArgumentException or KeyNotFoundException ? exception.Message.Split(':')[0] : "module.operation_failed";
        await using var transaction = await connection.BeginTransactionAsync(cancellationToken);
        await SetTenantAsync(connection, transaction, tenantId, cancellationToken);
        await using (var updateInstance = new NpgsqlCommand("update platform.module_instance set status='Failed',version=version+1 where tenant_id=$1 and id=$2 and status in ('Validating','Provisioning','AwaitingGoLive')", connection, transaction))
        {
            updateInstance.Parameters.AddWithValue(tenantId.Value); updateInstance.Parameters.AddWithValue(Guid.Parse(instance.Id));
            await updateInstance.ExecuteNonQueryAsync(cancellationToken);
        }
        await using (var update = new NpgsqlCommand("update platform.module_operation set status='Failed',operation_step='failed',error_code=$3,error_details_ref=null,lease_until=null,updated_at=now() where tenant_id=$1 and id=$2", connection, transaction))
        {
            update.Parameters.AddWithValue(tenantId.Value); update.Parameters.AddWithValue(operation.Id); update.Parameters.AddWithValue(code);
            await update.ExecuteNonQueryAsync(cancellationToken);
        }
        await NpgsqlAuditWriter.WriteAsync(connection, transaction, BuildAudit(tenantId, Guid.Parse(instance.Id), actorId, membershipId, "operation_failed", instance.Status.ToString(), code, operation.Id, operation.AttemptCount + 1, code), cancellationToken);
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
        return json is null ? new(operation.Id, operation.ModuleInstanceId, operation.Status, operation.Step, "Active", 0, operation.AttemptCount, operation.ErrorCode) : JsonSerializer.Deserialize<ModuleLifecycleCommandResult>(json)!;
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

    private sealed record DurableOperation(Guid Id, Guid ModuleInstanceId, string OperationType, string Status, Guid RequestedBy, string Step, int AttemptCount, string? ErrorCode, ModuleLifecycleCommandResult? Result = null);
}
