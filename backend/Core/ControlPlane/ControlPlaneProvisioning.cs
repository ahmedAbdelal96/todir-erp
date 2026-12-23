using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Core.Identity;
using Npgsql;
using Shared.Primitives.Identifiers;

namespace Core.ControlPlane;

public sealed record ControlPlaneProvisioningRequest(
    string TenantSlug,
    string TenantName,
    string LoginDomain,
    string LegalName,
    string CountryCode,
    string CurrencyCode,
    string TimeZone,
    string Locale,
    string BranchCode,
    string BranchName,
    string AdministratorName,
    string AdministratorEmailPrefix,
    Guid? CustomerId = null);

public sealed record ControlPlaneProvisioningOperation(
    Guid Id,
    Guid TenantId,
    Guid LegalEntityId,
    Guid BranchId,
    string Status,
    string? FailureCode,
    long Version,
    string? TemporaryPassword = null,
    IReadOnlyList<ControlPlaneProvisioningStep>? Steps = null,
    Guid? CustomerId = null);
public sealed record ControlPlaneProvisioningStep(string Key, string Status, int Attempts, DateTimeOffset? CompletedAt, string? FailureCode);

public interface IControlPlaneProvisioning
{
    Task<ControlPlaneProvisioningOperation> CreateAsync(Guid actorId, string idempotencyKey, ControlPlaneProvisioningRequest request, CancellationToken cancellationToken = default);
    Task<ControlPlaneProvisioningOperation> ExecuteAsync(Guid actorId, Guid operationId, ControlPlaneProvisioningRequest request, CancellationToken cancellationToken = default);
    Task<ControlPlaneProvisioningOperation?> LoadAsync(Guid operationId, CancellationToken cancellationToken = default);
    Task<ControlPlaneProvisioningOperation> RetryAsync(Guid actorId, Guid operationId, CancellationToken cancellationToken = default);
    Task<string> ResetAdministratorCredentialAsync(Guid operationId, CancellationToken cancellationToken = default);
}

public sealed class ControlPlaneProvisioningException(string code, bool conflict = false) : Exception(code)
{
    public string Code { get; } = code;
    public bool Conflict { get; } = conflict;
}

public sealed class ControlPlaneProvisioningService(
    NpgsqlDataSource dataSource,
    IUserAccountAdminStore accounts,
    IEnumerable<Core.Modules.IModuleManifestProvider> modules,
    TimeProvider clock) : IControlPlaneProvisioning
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);
    private static readonly string[] OfficeRolePermissions = ["platform.organization.read", "directory.party.read", "catalog.product.read", "finbase.currency.read"];

    public async Task<ControlPlaneProvisioningOperation> CreateAsync(Guid actorId, string idempotencyKey, ControlPlaneProvisioningRequest request, CancellationToken cancellationToken = default)
    {
        if (actorId == Guid.Empty || string.IsNullOrWhiteSpace(idempotencyKey) || idempotencyKey.Trim().Length is < 8 or > 160)
            throw new ControlPlaneProvisioningException("control_plane.provisioning_request_invalid");
        Validate(request);
        if (request.CustomerId == Guid.Empty)
            throw new ControlPlaneProvisioningException("control_plane.provisioning_request_invalid");
        var payload = JsonSerializer.Serialize(request, JsonOptions);
        var digest = Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(payload)));
        var id = Guid.CreateVersion7();
        var tenant = Guid.CreateVersion7();
        var entity = Guid.CreateVersion7();
        var branch = Guid.CreateVersion7();
        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        await using var transaction = await connection.BeginTransactionAsync(cancellationToken);
        if (request.CustomerId is { } customerId)
        {
            await using (var lockCustomer = new NpgsqlCommand("select pg_advisory_xact_lock(hashtextextended($1,0))", connection, transaction))
            {
                lockCustomer.Parameters.AddWithValue($"prov-customer:{customerId:D}");
                await lockCustomer.ExecuteNonQueryAsync(cancellationToken);
            }
            await using (var existsCustomer = new NpgsqlCommand("select exists(select 1 from platform.control_plane_customer where id=$1)", connection, transaction))
            {
                existsCustomer.Parameters.AddWithValue(customerId);
                if (!(bool)(await existsCustomer.ExecuteScalarAsync(cancellationToken) ?? false))
                    throw new ControlPlaneProvisioningException("control_plane.customer_not_found");
            }
            await using (var existingForCustomer = new NpgsqlCommand("select id,idempotency_key,request_sha256 from platform.control_plane_provisioning where customer_id=$1 for update", connection, transaction))
            {
                existingForCustomer.Parameters.AddWithValue(customerId);
                await using var existingReader = await existingForCustomer.ExecuteReaderAsync(System.Data.CommandBehavior.SingleRow, cancellationToken);
                if (await existingReader.ReadAsync(cancellationToken))
                {
                    var priorKey = existingReader.GetString(1);
                    var priorDigest = existingReader.GetString(2);
                    if (!string.Equals(priorKey, idempotencyKey.Trim(), StringComparison.Ordinal) || !string.Equals(priorDigest, digest, StringComparison.Ordinal))
                        throw new ControlPlaneProvisioningException("control_plane.customer_provisioning_exists", true);
                }
            }
        }
        var isNew = false;
        await using (var create = new NpgsqlCommand("insert into platform.control_plane_provisioning(id,idempotency_key,request_sha256,request_json,tenant_id,legal_entity_id,branch_id,status,created_by,customer_id) values($1,$2,$3,$4::jsonb,$5,$6,$7,'Requested',$8,$9) on conflict (created_by,idempotency_key) do nothing", connection, transaction))
        {
            create.Parameters.AddWithValue(id); create.Parameters.AddWithValue(idempotencyKey.Trim()); create.Parameters.AddWithValue(digest); create.Parameters.AddWithValue(payload);
            create.Parameters.AddWithValue(tenant); create.Parameters.AddWithValue(entity); create.Parameters.AddWithValue(branch); create.Parameters.AddWithValue(actorId);
            create.Parameters.AddWithValue((object?)request.CustomerId ?? DBNull.Value);
            isNew = await create.ExecuteNonQueryAsync(cancellationToken) == 1;
        }
        await using var lookup = new NpgsqlCommand("select id,tenant_id,legal_entity_id,branch_id,request_sha256,status,failure_code,version,customer_id from platform.control_plane_provisioning where created_by=$1 and idempotency_key=$2 for update", connection, transaction);
        lookup.Parameters.AddWithValue(actorId); lookup.Parameters.AddWithValue(idempotencyKey.Trim());
        await using var reader = await lookup.ExecuteReaderAsync(cancellationToken);
        if (!await reader.ReadAsync(cancellationToken)) throw new ControlPlaneProvisioningException("control_plane.provisioning_unavailable");
        var existingId = reader.GetGuid(0); var existingTenant = reader.GetGuid(1); var existingEntity = reader.GetGuid(2); var existingBranch = reader.GetGuid(3);
        var existingDigest = reader.GetString(4); var status = reader.GetString(5); var failure = reader.IsDBNull(6) ? null : reader.GetString(6); var version = reader.GetInt64(7);
        Guid? existingCustomerId = reader.IsDBNull(8) ? null : reader.GetGuid(8);
        await reader.DisposeAsync();
        if (!string.Equals(existingDigest, digest, StringComparison.Ordinal)) throw new ControlPlaneProvisioningException("control_plane.idempotency_conflict", true);
        if (isNew)
        {
            await using var audit = new NpgsqlCommand("insert into platform.control_plane_provisioning_audit(id,provisioning_id,actor_identity_id,action,details) values($1,$2,$3,'Requested',jsonb_build_object('tenantName',$4,'tenantSlug',$5))", connection, transaction);
            audit.Parameters.AddWithValue(Guid.CreateVersion7()); audit.Parameters.AddWithValue(existingId); audit.Parameters.AddWithValue(actorId); audit.Parameters.AddWithValue(request.TenantName.Trim()); audit.Parameters.AddWithValue(request.TenantSlug.Trim().ToLowerInvariant());
            await audit.ExecuteNonQueryAsync(cancellationToken);
        }
        if (status is "Ready" or "Provisioning") { await transaction.CommitAsync(cancellationToken); return new(existingId, existingTenant, existingEntity, existingBranch, status, failure, version, CustomerId: existingCustomerId); }
        await using (var reset = new NpgsqlCommand("update platform.control_plane_provisioning set status='Provisioning',failure_code=null,updated_at=$2,version=version+1 where id=$1", connection, transaction))
        {
            reset.Parameters.AddWithValue(existingId); reset.Parameters.AddWithValue(clock.GetUtcNow()); await reset.ExecuteNonQueryAsync(cancellationToken);
        }
        await using (var step = new NpgsqlCommand("insert into platform.control_plane_provisioning_step(provisioning_id,step_key,status) values($1,'TenantOrganization','Pending'),($1,'InitialAdministrator','Pending') on conflict do nothing", connection, transaction))
        {
            step.Parameters.AddWithValue(existingId); await step.ExecuteNonQueryAsync(cancellationToken);
        }
        await transaction.CommitAsync(cancellationToken);
        return new(existingId, existingTenant, existingEntity, existingBranch, "Provisioning", null, version + 1, CustomerId: existingCustomerId);
    }

    public async Task<ControlPlaneProvisioningOperation> ExecuteAsync(Guid actorId, Guid operationId, ControlPlaneProvisioningRequest request, CancellationToken cancellationToken = default)
    {
        Validate(request);
        Guid tenantId; Guid entityId; Guid branchId; string status; long operationVersion;
        await using (var connection = await dataSource.OpenConnectionAsync(cancellationToken))
        await using (var transaction = await connection.BeginTransactionAsync(cancellationToken))
        {
            await using var load = new NpgsqlCommand("select tenant_id,legal_entity_id,branch_id,status,version from platform.control_plane_provisioning where id=$1 for update", connection, transaction);
            load.Parameters.AddWithValue(operationId);
            await using var reader = await load.ExecuteReaderAsync(cancellationToken);
            if (!await reader.ReadAsync(cancellationToken)) throw new ControlPlaneProvisioningException("control_plane.provisioning_not_found");
            tenantId = reader.GetGuid(0); entityId = reader.GetGuid(1); branchId = reader.GetGuid(2); status = reader.GetString(3); operationVersion = reader.GetInt64(4);
            await reader.DisposeAsync();
            if (status == "Ready")
            {
                await transaction.CommitAsync(cancellationToken);
                return await LoadAsync(operationId, cancellationToken) ?? throw new ControlPlaneProvisioningException("control_plane.provisioning_not_found");
            }
            await using var setTenant = new NpgsqlCommand("select set_config('app.tenant_id',$1,true)", connection, transaction);
            setTenant.Parameters.AddWithValue(tenantId.ToString("D")); await setTenant.ExecuteNonQueryAsync(cancellationToken);
            await using (var tenant = new NpgsqlCommand("insert into platform.tenant(id,slug,display_name,status,created_at,version,login_domain,normalized_login_domain) values($1,$2,$3,'Provisioning',$4,1,$5,$5) on conflict (id) do nothing", connection, transaction))
            {
                tenant.Parameters.AddWithValue(tenantId); tenant.Parameters.AddWithValue(request.TenantSlug.Trim().ToLowerInvariant()); tenant.Parameters.AddWithValue(request.TenantName.Trim()); tenant.Parameters.AddWithValue(clock.GetUtcNow()); tenant.Parameters.AddWithValue(request.LoginDomain.Trim().ToLowerInvariant()); await tenant.ExecuteNonQueryAsync(cancellationToken);
            }
            await using (var legal = new NpgsqlCommand("insert into platform.legal_entity(id,tenant_id,code,legal_name,country_code,base_currency_code,timezone,locale,status,created_at,version) values($1,$2,'MAIN',$3,$4,$5,$6,$7,'Active',$8,1) on conflict (tenant_id,code) do nothing", connection, transaction))
            {
                legal.Parameters.AddWithValue(entityId); legal.Parameters.AddWithValue(tenantId); legal.Parameters.AddWithValue(request.LegalName.Trim()); legal.Parameters.AddWithValue(request.CountryCode.Trim().ToUpperInvariant()); legal.Parameters.AddWithValue(request.CurrencyCode.Trim().ToUpperInvariant()); legal.Parameters.AddWithValue(request.TimeZone.Trim()); legal.Parameters.AddWithValue(request.Locale.Trim()); legal.Parameters.AddWithValue(clock.GetUtcNow()); await legal.ExecuteNonQueryAsync(cancellationToken);
            }
            await using (var verifyEntity = new NpgsqlCommand("select id from platform.legal_entity where tenant_id=$1 and code='MAIN'", connection, transaction))
            { verifyEntity.Parameters.AddWithValue(tenantId); if ((Guid?)await verifyEntity.ExecuteScalarAsync(cancellationToken) != entityId) throw new ControlPlaneProvisioningException("control_plane.provisioning_entity_conflict", true); }
            await using (var branch = new NpgsqlCommand("insert into platform.branch(id,tenant_id,legal_entity_id,code,name,timezone_override,status,created_at,version) values($1,$2,$3,$4,$5,$6,'Active',$7,1) on conflict (tenant_id,legal_entity_id,code) do nothing", connection, transaction))
            {
                branch.Parameters.AddWithValue(branchId); branch.Parameters.AddWithValue(tenantId); branch.Parameters.AddWithValue(entityId); branch.Parameters.AddWithValue(request.BranchCode.Trim().ToUpperInvariant()); branch.Parameters.AddWithValue(request.BranchName.Trim()); branch.Parameters.AddWithValue(request.TimeZone.Trim()); branch.Parameters.AddWithValue(clock.GetUtcNow()); await branch.ExecuteNonQueryAsync(cancellationToken);
            }
            await using (var verifyBranch = new NpgsqlCommand("select id from platform.branch where tenant_id=$1 and legal_entity_id=$2 and code=$3", connection, transaction))
            { verifyBranch.Parameters.AddWithValue(tenantId); verifyBranch.Parameters.AddWithValue(entityId); verifyBranch.Parameters.AddWithValue(request.BranchCode.Trim().ToUpperInvariant()); if ((Guid?)await verifyBranch.ExecuteScalarAsync(cancellationToken) != branchId) throw new ControlPlaneProvisioningException("control_plane.provisioning_branch_conflict", true); }
            var foundationModules = modules.Select(module => module.Manifest)
                .Where(manifest => string.Equals(manifest.Id, "platform-kernel", StringComparison.Ordinal)
                    || (manifest.Layer == "L1" && manifest.Type == "foundation" && !manifest.Purchasable))
                .OrderBy(manifest => manifest.Id, StringComparer.Ordinal).ToArray();
            if (!foundationModules.Any(manifest => string.Equals(manifest.Id, "platform-kernel", StringComparison.Ordinal)))
                throw new ControlPlaneProvisioningException("control_plane.platform_module_unavailable", true);
            foreach (var foundationModule in foundationModules)
            {
                await using var foundationInstance = new NpgsqlCommand("insert into platform.module_instance(id,tenant_id,module_id,scope_type,scope_id,status,manifest_version,version) values($1,$2,$3,'tenant',null,'Active',$4,1) on conflict do nothing", connection, transaction);
                foundationInstance.Parameters.AddWithValue(Guid.CreateVersion7()); foundationInstance.Parameters.AddWithValue(tenantId); foundationInstance.Parameters.AddWithValue(foundationModule.Id); foundationInstance.Parameters.AddWithValue(foundationModule.Version);
                await foundationInstance.ExecuteNonQueryAsync(cancellationToken);
            }
            var administratorRoleId = await EnsureAdministratorRoleAsync(connection, transaction, tenantId, cancellationToken);
            var officeRoleId = await EnsureOfficeRoleAsync(connection, transaction, tenantId, cancellationToken);
            await using (var permissions = new NpgsqlCommand("insert into platform.role_permission(tenant_id,role_id,permission_code) select $1,$2,permission_code from unnest($3::text[]) as requested(permission_code) on conflict do nothing", connection, transaction))
            {
                var codes = modules.SelectMany(module => module.Manifest.Permissions).Append("platform.organization.read").Append("platform.identity.manage").Append("platform.role.manage").Append("platform.tenancy.manage").Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal).ToArray();
                permissions.Parameters.AddWithValue(tenantId); permissions.Parameters.AddWithValue(administratorRoleId); permissions.Parameters.AddWithValue(codes); await permissions.ExecuteNonQueryAsync(cancellationToken);
            }
            await using (var permissions = new NpgsqlCommand("insert into platform.role_permission(tenant_id,role_id,permission_code) select $1,$2,permission_code from unnest($3::text[]) as requested(permission_code) on conflict do nothing", connection, transaction))
            {
                permissions.Parameters.AddWithValue(tenantId); permissions.Parameters.AddWithValue(officeRoleId);
                permissions.Parameters.AddWithValue(OfficeRolePermissions);
                await permissions.ExecuteNonQueryAsync(cancellationToken);
            }
            var organizationStepCompleted = false;
            await using (var step = new NpgsqlCommand("update platform.control_plane_provisioning_step set status='Complete',attempts=attempts+1,completed_at=$2,updated_at=$2 where provisioning_id=$1 and step_key='TenantOrganization' and status<>'Complete'", connection, transaction))
            {
                step.Parameters.AddWithValue(operationId); step.Parameters.AddWithValue(clock.GetUtcNow()); organizationStepCompleted = await step.ExecuteNonQueryAsync(cancellationToken) == 1;
            }
            if (organizationStepCompleted)
            {
                await using var audit = new NpgsqlCommand("insert into platform.control_plane_provisioning_audit(id,provisioning_id,actor_identity_id,action,details) values($1,$2,$3,'TenantOrganizationReady',jsonb_build_object('tenantId',$4,'legalEntityId',$5,'branchId',$6))", connection, transaction);
                audit.Parameters.AddWithValue(Guid.CreateVersion7()); audit.Parameters.AddWithValue(operationId); audit.Parameters.AddWithValue(actorId); audit.Parameters.AddWithValue(tenantId); audit.Parameters.AddWithValue(entityId); audit.Parameters.AddWithValue(branchId); await audit.ExecuteNonQueryAsync(cancellationToken);
            }
            await transaction.CommitAsync(cancellationToken);
            var administratorLease = Guid.CreateVersion7();
            await using (var leaseConnection = await dataSource.OpenConnectionAsync(cancellationToken))
            await using (var leaseTransaction = await leaseConnection.BeginTransactionAsync(cancellationToken))
            {
                await using var claim = new NpgsqlCommand("update platform.control_plane_provisioning_step set status='Running',lease_token=$2,lease_until=$3,attempts=attempts+1,updated_at=$4 where provisioning_id=$1 and step_key='InitialAdministrator' and status<>'Complete' and (status<>'Running' or lease_until<=now()) returning 1", leaseConnection, leaseTransaction);
                claim.Parameters.AddWithValue(operationId); claim.Parameters.AddWithValue(administratorLease); claim.Parameters.AddWithValue(clock.GetUtcNow().AddMinutes(5)); claim.Parameters.AddWithValue(clock.GetUtcNow());
                if (await claim.ExecuteScalarAsync(cancellationToken) is null)
                {
                    await leaseTransaction.CommitAsync(cancellationToken);
                    return await LoadAsync(operationId, cancellationToken) ?? throw new ControlPlaneProvisioningException("control_plane.provisioning_not_found");
                }
                await leaseTransaction.CommitAsync(cancellationToken);
            }
            try
            {
                var existing = await accounts.ListAsync(new TenantId(tenantId), request.AdministratorEmailPrefix.Trim(), null, 0, 10, cancellationToken);
                var email = $"{request.AdministratorEmailPrefix.Trim().ToLowerInvariant()}@{request.LoginDomain.Trim().ToLowerInvariant()}";
                var user = existing.Items.FirstOrDefault(item => string.Equals(item.Email, email, StringComparison.OrdinalIgnoreCase));
                string? temporaryPassword = null;
                if (user is null)
                {
                    var created = await accounts.CreateInitialAdministratorAsync(new TenantId(tenantId), request.AdministratorName, request.AdministratorEmailPrefix, [administratorRoleId], cancellationToken);
                    user = created.User; temporaryPassword = created.TemporaryPassword;
                }
                await using var membershipConnection = await dataSource.OpenConnectionAsync(cancellationToken);
                await using var membershipTransaction = await membershipConnection.BeginTransactionAsync(cancellationToken);
                await using (var context = new NpgsqlCommand("select set_config('app.tenant_id',$1,true)", membershipConnection, membershipTransaction))
                { context.Parameters.AddWithValue(tenantId.ToString("D")); await context.ExecuteNonQueryAsync(cancellationToken); }
                await using (var defaults = new NpgsqlCommand("update platform.membership set default_legal_entity_id=$3,default_branch_id=$4,version=version+1 where tenant_id=$1 and identity_id=$2 and (default_legal_entity_id is distinct from $3 or default_branch_id is distinct from $4)", membershipConnection, membershipTransaction))
                { defaults.Parameters.AddWithValue(tenantId); defaults.Parameters.AddWithValue(user.Id); defaults.Parameters.AddWithValue(entityId); defaults.Parameters.AddWithValue(branchId); await defaults.ExecuteNonQueryAsync(cancellationToken); }
                await using (var activateTenant = new NpgsqlCommand("update platform.tenant set status='Active',version=version+1 where id=$1 and status='Provisioning'", membershipConnection, membershipTransaction))
                { activateTenant.Parameters.AddWithValue(tenantId); await activateTenant.ExecuteNonQueryAsync(cancellationToken); }
                await using (var ready = new NpgsqlCommand("update platform.control_plane_provisioning set status='Ready',failure_code=null,updated_at=$2,version=version+1 where id=$1", membershipConnection, membershipTransaction))
                { ready.Parameters.AddWithValue(operationId); ready.Parameters.AddWithValue(clock.GetUtcNow()); await ready.ExecuteNonQueryAsync(cancellationToken); }
                await using (var adminStep = new NpgsqlCommand("update platform.control_plane_provisioning_step set status='Complete',lease_token=null,lease_until=null,completed_at=$3,updated_at=$3 where provisioning_id=$1 and step_key='InitialAdministrator' and lease_token=$2", membershipConnection, membershipTransaction))
                { adminStep.Parameters.AddWithValue(operationId); adminStep.Parameters.AddWithValue(administratorLease); adminStep.Parameters.AddWithValue(clock.GetUtcNow()); if (await adminStep.ExecuteNonQueryAsync(cancellationToken) != 1) throw new ControlPlaneProvisioningException("control_plane.provisioning_lease_lost"); }
                await using (var audit = new NpgsqlCommand("insert into platform.control_plane_provisioning_audit(id,provisioning_id,actor_identity_id,action,details) values($1,$2,$3,'AdministratorReady',jsonb_build_object('identityId',$4))", membershipConnection, membershipTransaction))
                { audit.Parameters.AddWithValue(Guid.CreateVersion7()); audit.Parameters.AddWithValue(operationId); audit.Parameters.AddWithValue(actorId); audit.Parameters.AddWithValue(user.Id); await audit.ExecuteNonQueryAsync(cancellationToken); }
                await membershipTransaction.CommitAsync(cancellationToken);
                var completed = await LoadAsync(operationId, cancellationToken) ?? throw new ControlPlaneProvisioningException("control_plane.provisioning_not_found");
                return completed with { TemporaryPassword = temporaryPassword };
            }
            catch (Exception exception) when (exception is not OperationCanceledException)
            {
                await MarkRecoverableAsync(actorId, operationId, administratorLease, "control_plane.provisioning_owner_step_failed", cancellationToken);
                throw new ControlPlaneProvisioningException("control_plane.provisioning_recoverable_failure");
            }
        }
    }

    public async Task<ControlPlaneProvisioningOperation?> LoadAsync(Guid operationId, CancellationToken cancellationToken = default)
    {
        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        await using var command = new NpgsqlCommand("select id,tenant_id,legal_entity_id,branch_id,status,failure_code,version,customer_id from platform.control_plane_provisioning where id=$1", connection);
        command.Parameters.AddWithValue(operationId);
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        if (!await reader.ReadAsync(cancellationToken)) return null;
        var result = new ControlPlaneProvisioningOperation(reader.GetGuid(0), reader.GetGuid(1), reader.GetGuid(2), reader.GetGuid(3), reader.GetString(4), reader.IsDBNull(5) ? null : reader.GetString(5), reader.GetInt64(6), CustomerId: reader.IsDBNull(7) ? null : reader.GetGuid(7));
        await reader.DisposeAsync();
        await using var stepsCommand = new NpgsqlCommand("select step_key,status,attempts,completed_at,failure_code from platform.control_plane_provisioning_step where provisioning_id=$1 order by step_key", connection);
        stepsCommand.Parameters.AddWithValue(operationId);
        await using var stepsReader = await stepsCommand.ExecuteReaderAsync(cancellationToken);
        var steps = new List<ControlPlaneProvisioningStep>();
        while (await stepsReader.ReadAsync(cancellationToken)) steps.Add(new(stepsReader.GetString(0), stepsReader.GetString(1), stepsReader.GetInt32(2), stepsReader.IsDBNull(3) ? null : stepsReader.GetFieldValue<DateTimeOffset>(3), stepsReader.IsDBNull(4) ? null : stepsReader.GetString(4)));
        return result with { Steps = steps };
    }

    public async Task<ControlPlaneProvisioningOperation> RetryAsync(Guid actorId, Guid operationId, CancellationToken cancellationToken = default)
    {
        string payload;
        await using (var connection = await dataSource.OpenConnectionAsync(cancellationToken))
        await using (var command = new NpgsqlCommand("select request_json::text from platform.control_plane_provisioning where id=$1 and status in ('FailedRecoverable','Provisioning')", connection))
        {
            command.Parameters.AddWithValue(operationId);
            payload = (string?)await command.ExecuteScalarAsync(cancellationToken) ?? throw new ControlPlaneProvisioningException("control_plane.provisioning_not_recoverable");
        }
        var request = JsonSerializer.Deserialize<ControlPlaneProvisioningRequest>(payload, JsonOptions)
            ?? throw new ControlPlaneProvisioningException("control_plane.provisioning_request_unavailable");
        return await ExecuteAsync(actorId, operationId, request, cancellationToken);
    }

    public async Task<string> ResetAdministratorCredentialAsync(Guid operationId, CancellationToken cancellationToken = default)
    {
        Guid tenantId; ControlPlaneProvisioningRequest request;
        await using (var connection = await dataSource.OpenConnectionAsync(cancellationToken))
        await using (var command = new NpgsqlCommand("select tenant_id,request_json::text from platform.control_plane_provisioning where id=$1 and status='Ready'", connection))
        {
            command.Parameters.AddWithValue(operationId);
            await using var reader = await command.ExecuteReaderAsync(cancellationToken);
            if (!await reader.ReadAsync(cancellationToken)) throw new ControlPlaneProvisioningException("control_plane.provisioning_not_ready");
            tenantId = reader.GetGuid(0);
            request = JsonSerializer.Deserialize<ControlPlaneProvisioningRequest>(reader.GetString(1), JsonOptions)
                ?? throw new ControlPlaneProvisioningException("control_plane.provisioning_request_unavailable");
        }
        var users = await accounts.ListAsync(new TenantId(tenantId), request.AdministratorEmailPrefix, null, 0, 10, cancellationToken);
        var email = LoginDomainConventions.BuildEmail(request.AdministratorEmailPrefix, request.LoginDomain);
        var administrator = users.Items.SingleOrDefault(user => string.Equals(user.Email, email, StringComparison.OrdinalIgnoreCase))
            ?? throw new ControlPlaneProvisioningException("control_plane.administrator_not_found");
        return await accounts.ResetPasswordAsync(new TenantId(tenantId), new IdentityId(administrator.Id), cancellationToken)
            ?? throw new ControlPlaneProvisioningException("control_plane.administrator_reset_failed");
    }

    private static async Task<Guid> EnsureAdministratorRoleAsync(NpgsqlConnection connection, NpgsqlTransaction transaction, Guid tenantId, CancellationToken cancellationToken)
    {
        await using var command = new NpgsqlCommand("insert into platform.role(id,tenant_id,code,name,is_system_template,is_active,version) values($1,$2,'company_administrator','Company administrator',false,true,1) on conflict (tenant_id,code) do update set is_active=true,version=case when platform.role.is_active then platform.role.version else platform.role.version+1 end returning id", connection, transaction);
        command.Parameters.AddWithValue(Guid.CreateVersion7()); command.Parameters.AddWithValue(tenantId);
        return (Guid)(await command.ExecuteScalarAsync(cancellationToken) ?? throw new InvalidOperationException("control_plane.provisioning_role_failed"));
    }

    private static async Task<Guid> EnsureOfficeRoleAsync(NpgsqlConnection connection, NpgsqlTransaction transaction, Guid tenantId, CancellationToken cancellationToken)
    {
        await using var command = new NpgsqlCommand("insert into platform.role(id,tenant_id,code,name,is_system_template,is_active,version) values($1,$2,'office','موظف',true,true,1) on conflict (tenant_id,code) do update set is_active=true,version=case when platform.role.is_active then platform.role.version else platform.role.version+1 end returning id", connection, transaction);
        command.Parameters.AddWithValue(Guid.CreateVersion7()); command.Parameters.AddWithValue(tenantId);
        return (Guid)(await command.ExecuteScalarAsync(cancellationToken) ?? throw new InvalidOperationException("control_plane.provisioning_role_failed"));
    }

    private async Task MarkRecoverableAsync(Guid actorId, Guid operationId, Guid leaseToken, string code, CancellationToken cancellationToken)
    {
        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        await using var transaction = await connection.BeginTransactionAsync(cancellationToken);
        await using var command = new NpgsqlCommand("update platform.control_plane_provisioning set status='FailedRecoverable',failure_code=$2,updated_at=$3,version=version+1 where id=$1 and status<>'Ready'", connection, transaction);
        command.Parameters.AddWithValue(operationId); command.Parameters.AddWithValue(code); command.Parameters.AddWithValue(clock.GetUtcNow()); await command.ExecuteNonQueryAsync(cancellationToken);
        await using (var release = new NpgsqlCommand("update platform.control_plane_provisioning_step set status='FailedRecoverable',failure_code=$3,lease_token=null,lease_until=null,updated_at=$4 where provisioning_id=$1 and step_key='InitialAdministrator' and lease_token=$2", connection, transaction))
        { release.Parameters.AddWithValue(operationId); release.Parameters.AddWithValue(leaseToken); release.Parameters.AddWithValue(code); release.Parameters.AddWithValue(clock.GetUtcNow()); await release.ExecuteNonQueryAsync(cancellationToken); }
        await using var audit = new NpgsqlCommand("insert into platform.control_plane_provisioning_audit(id,provisioning_id,actor_identity_id,action,details) values($1,$2,$3,'RecoveryScheduled',jsonb_build_object('failureCode',$4))", connection, transaction);
        audit.Parameters.AddWithValue(Guid.CreateVersion7()); audit.Parameters.AddWithValue(operationId); audit.Parameters.AddWithValue(actorId); audit.Parameters.AddWithValue(code); await audit.ExecuteNonQueryAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
    }

    private static void Validate(ControlPlaneProvisioningRequest request)
    {
        if (string.IsNullOrWhiteSpace(request.TenantSlug) || request.TenantSlug.Trim().Length > 80 || request.TenantSlug.Any(character => !(char.IsAsciiLetterOrDigit(character) || character == '-'))
            || string.IsNullOrWhiteSpace(request.TenantName) || request.TenantName.Trim().Length > 200
            || string.IsNullOrWhiteSpace(request.LoginDomain) || request.LoginDomain.Trim().Length > 120 || request.LoginDomain.Contains('@') || request.LoginDomain.Contains('/') || request.LoginDomain.Contains(':')
            || string.IsNullOrWhiteSpace(request.LegalName) || request.LegalName.Trim().Length > 240
            || string.IsNullOrWhiteSpace(request.CountryCode) || request.CountryCode.Trim().Length != 2 || request.CountryCode.Any(character => !char.IsAsciiLetter(character))
            || string.IsNullOrWhiteSpace(request.CurrencyCode) || request.CurrencyCode.Trim().Length != 3 || request.CurrencyCode.Any(character => !char.IsAsciiLetter(character))
            || string.IsNullOrWhiteSpace(request.TimeZone) || string.IsNullOrWhiteSpace(request.Locale)
            || string.IsNullOrWhiteSpace(request.BranchCode) || request.BranchCode.Trim().Length > 30 || string.IsNullOrWhiteSpace(request.BranchName) || request.BranchName.Trim().Length > 200
            || string.IsNullOrWhiteSpace(request.AdministratorName) || request.AdministratorName.Trim().Length > 200)
            throw new ControlPlaneProvisioningException("control_plane.provisioning_request_invalid");
        try { _ = TimeZoneInfo.FindSystemTimeZoneById(request.TimeZone); } catch (TimeZoneNotFoundException) { throw new ControlPlaneProvisioningException("control_plane.timezone_invalid"); }
        catch (InvalidTimeZoneException) { throw new ControlPlaneProvisioningException("control_plane.timezone_invalid"); }
        try { _ = System.Globalization.CultureInfo.GetCultureInfo(request.Locale); } catch (System.Globalization.CultureNotFoundException) { throw new ControlPlaneProvisioningException("control_plane.locale_invalid"); }
        try { _ = LoginDomainConventions.NormalizeDomain(request.LoginDomain); _ = LoginDomainConventions.NormalizePrefix(request.AdministratorEmailPrefix); }
        catch (ArgumentException) { throw new ControlPlaneProvisioningException("control_plane.administrator_email_invalid"); }
    }
}

public sealed class UnavailableControlPlaneProvisioning : IControlPlaneProvisioning
{
    private static ControlPlaneProvisioningException Unavailable() => new("control_plane.provisioning_unavailable");
    public Task<ControlPlaneProvisioningOperation> CreateAsync(Guid actorId, string idempotencyKey, ControlPlaneProvisioningRequest request, CancellationToken cancellationToken = default) => throw Unavailable();
    public Task<ControlPlaneProvisioningOperation> ExecuteAsync(Guid actorId, Guid operationId, ControlPlaneProvisioningRequest request, CancellationToken cancellationToken = default) => throw Unavailable();
    public Task<ControlPlaneProvisioningOperation?> LoadAsync(Guid operationId, CancellationToken cancellationToken = default) => throw Unavailable();
    public Task<ControlPlaneProvisioningOperation> RetryAsync(Guid actorId, Guid operationId, CancellationToken cancellationToken = default) => throw Unavailable();
    public Task<string> ResetAdministratorCredentialAsync(Guid operationId, CancellationToken cancellationToken = default) => throw Unavailable();
}
