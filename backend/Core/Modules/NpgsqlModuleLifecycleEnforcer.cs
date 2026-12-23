using Npgsql;
using Shared.Primitives.Identifiers;

namespace Core.Modules;

public sealed class NpgsqlModuleLifecycleEnforcer(
    NpgsqlDataSource dataSource,
    IModuleRegistry? registry = null,
    Core.Entitlements.IEntitlementSnapshotStore? entitlementStore = null,
    Core.Entitlements.IEntitlementVerifier? entitlementVerifier = null) : IModuleLifecycleEnforcer
{
    private static readonly HashSet<string> ValidStatuses = new(StringComparer.OrdinalIgnoreCase)
    {
        "Active", "ReadOnly", "WindDown", "Disabled", "Failed", "Requested", "Validating", "Provisioning", "AwaitingGoLive"
    };

    public async Task<ModuleAccessDecision> EvaluateAccessAsync(TenantId tenantId, string moduleId, Guid? legalEntityId = null, bool isMutation = false, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(moduleId))
        {
            return new ModuleAccessDecision(false, false, "Disabled", "module.invalid_id");
        }

        var normalizedModuleId = moduleId.Trim().ToLowerInvariant();

        // 1. Check registry: Unknown modules must NOT receive automatic operational access (FAIL CLOSED)
        ModuleManifest manifest;
        if (registry is not null)
        {
            try
            {
                manifest = registry.Find(normalizedModuleId);
            }
            catch (KeyNotFoundException)
            {
                return new ModuleAccessDecision(false, false, "Disabled", "module.unknown");
            }
        }
        else
        {
            return new ModuleAccessDecision(false, false, "Disabled", "module.registry_unavailable");
        }

        var isLegacyTenant = false;
        if (manifest.Purchasable)
        {
            var snapshot = entitlementStore is null
                ? null
                : await entitlementStore.LoadLatestAsync(tenantId, cancellationToken);
            if (snapshot is null)
            {
                isLegacyTenant = await HasLegacyModuleGrantAsync(tenantId, normalizedModuleId, cancellationToken);
                if (!isLegacyTenant)
                    return new ModuleAccessDecision(false, false, "Disabled", "module.unentitled");
            }
            else if (entitlementVerifier?.Verify(snapshot) != true ||
                     !snapshot.Modules.Contains(normalizedModuleId, StringComparer.OrdinalIgnoreCase))
            {
                return new ModuleAccessDecision(false, false, "Disabled", "module.unentitled");
            }
        }

        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        await using var tx = await connection.BeginTransactionAsync(cancellationToken);
        await using (var setTenant = new NpgsqlCommand("select set_config('app.tenant_id', $1, true)", connection, tx))
        {
            setTenant.Parameters.AddWithValue(tenantId.Value.ToString("D"));
            await setTenant.ExecuteNonQueryAsync(cancellationToken);
        }

        if (legalEntityId.HasValue)
        {
            await using var scopeCommand = new NpgsqlCommand("select exists(select 1 from platform.legal_entity where tenant_id = $1 and id = $2)", connection, tx);
            scopeCommand.Parameters.AddWithValue(tenantId.Value);
            scopeCommand.Parameters.AddWithValue(legalEntityId.Value);
            if (!(bool)(await scopeCommand.ExecuteScalarAsync(cancellationToken) ?? false))
            {
                await tx.CommitAsync(cancellationToken);
                return new ModuleAccessDecision(false, false, "Disabled", "scope.invalid");
            }
        }

        // Scoped Module Instance Status Resolution (LegalEntity override, fallback to Tenant scope)
        const string instanceSql = """
            select scope_type, status from platform.module_instance
            where tenant_id = $1 and lower(module_id) = lower($2)
              and (
                (scope_type = 'legal_entity' and scope_id = $3)
                or (scope_type = 'tenant')
              )
            order by case when scope_type = 'legal_entity' then 0 else 1 end, id
            """;
        await using var command = new NpgsqlCommand(instanceSql, connection, tx);
        command.Parameters.AddWithValue(tenantId.Value);
        command.Parameters.AddWithValue(normalizedModuleId);
        command.Parameters.AddWithValue(NpgsqlTypes.NpgsqlDbType.Uuid, (object?)legalEntityId ?? DBNull.Value);
        var scopedStatuses = new List<(string ScopeType, string Status)>();
        await using (var reader = await command.ExecuteReaderAsync(cancellationToken))
        {
            while (await reader.ReadAsync(cancellationToken)) scopedStatuses.Add((reader.GetString(0), reader.GetString(1)));
        }
        await tx.CommitAsync(cancellationToken);

        var exact = legalEntityId.HasValue
            ? scopedStatuses.Where(row => string.Equals(row.ScopeType, "legal_entity", StringComparison.OrdinalIgnoreCase)).ToArray()
            : [];
        var tenant = scopedStatuses.Where(row => string.Equals(row.ScopeType, "tenant", StringComparison.OrdinalIgnoreCase)).ToArray();
        if (exact.Length > 1 || (!legalEntityId.HasValue && tenant.Length > 1) || (legalEntityId.HasValue && exact.Length == 0 && tenant.Length > 1))
            return new ModuleAccessDecision(false, false, "Disabled", "module.instance_ambiguous");

        var rawStatus = exact.Length == 1 ? exact[0].Status : tenant.Length == 1 ? tenant[0].Status : null;
        return EvaluateStatus(rawStatus, manifest.Purchasable && !isLegacyTenant, isMutation);
    }

    private async Task<bool> HasLegacyModuleGrantAsync(TenantId tenantId, string moduleId, CancellationToken cancellationToken)
    {
        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        await using var transaction = await connection.BeginTransactionAsync(cancellationToken);
        await using (var context = new NpgsqlCommand("select set_config('app.tenant_id',$1,true)", connection, transaction))
        {
            context.Parameters.AddWithValue(tenantId.Value.ToString("D"));
            await context.ExecuteNonQueryAsync(cancellationToken);
        }

        const string sql = "select module_entitlement_mode='LegacyGrandfathered' and exists(select 1 from jsonb_array_elements_text(legacy_module_ids) as module_entry(module_id) where lower(module_entry.module_id)=lower($2)) from platform.tenant where id=$1";
        await using var command = new NpgsqlCommand(sql, connection, transaction);
        command.Parameters.AddWithValue(tenantId.Value);
        command.Parameters.AddWithValue(moduleId);
        var eligible = (bool?)await command.ExecuteScalarAsync(cancellationToken) ?? false;
        await transaction.CommitAsync(cancellationToken);
        return eligible;
    }

    public static ModuleAccessDecision EvaluateStatus(string? rawStatus, bool isPurchasable, bool isMutation)
    {
        string status;
        if (rawStatus is not null)
        {
            status = rawStatus;
            if (!ValidStatuses.Contains(status))
            {
                // Invalid or unknown lifecycle status must FAIL CLOSED
                return new ModuleAccessDecision(false, false, "Disabled", "module.invalid_status");
            }
        }
        else
        {
            // Missing module instance:
            // Core/non-purchasable modules default to Active.
            // Purchasable modules require explicit operational activation; fail closed if absent.
            if (!isPurchasable)
            {
                status = "Active";
            }
            else
            {
                return new ModuleAccessDecision(false, false, "Disabled", "module.not_activated");
            }
        }

        var normStatus = status.ToLowerInvariant();

        if (normStatus is "readonly" or "winddown")
        {
            if (isMutation)
            {
                var code = normStatus == "winddown" ? "module.lifecycle_wind_down" : "module.lifecycle_readonly";
                return new ModuleAccessDecision(false, true, status, code);
            }
            return new ModuleAccessDecision(true, true, status, null);
        }

        if (normStatus is "disabled" or "failed" or "deactivated" or "requested" or "validating" or "provisioning" or "awaitinggolive")
        {
            return new ModuleAccessDecision(false, false, status, "module.disabled");
        }

        if (normStatus is "active")
        {
            return new ModuleAccessDecision(true, false, "Active", null);
        }

        return new ModuleAccessDecision(false, false, "Disabled", "module.invalid_status");
    }

    public async Task<string> GetStatusAsync(TenantId tenantId, string moduleId, Guid? legalEntityId = null, CancellationToken cancellationToken = default)
    {
        var decision = await EvaluateAccessAsync(tenantId, moduleId, legalEntityId, false, cancellationToken);
        return decision.Status;
    }

    public async Task<bool> CanMutateAsync(TenantId tenantId, string moduleId, Guid? legalEntityId = null, CancellationToken cancellationToken = default)
    {
        var decision = await EvaluateAccessAsync(tenantId, moduleId, legalEntityId, true, cancellationToken);
        return decision.Allowed;
    }
}
