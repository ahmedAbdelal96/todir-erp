using System.Security.Cryptography;
using System.Text.Json;
using DbMigrator;
using DbMigrator.SeedData;
using Npgsql;

var seedDevelopment = args.Length == 2 && string.Equals(args[0], "--seed", StringComparison.OrdinalIgnoreCase) && string.Equals(args[1], "development", StringComparison.OrdinalIgnoreCase);
var seedControlPlaneDevelopment = args.Length == 1 && string.Equals(args[0], "--seed-control-plane-development", StringComparison.OrdinalIgnoreCase);
var developmentPreflight = args.Length == 1 && string.Equals(args[0], "--preflight-development", StringComparison.OrdinalIgnoreCase);
var bootstrapOperatorTenantId = Guid.Empty;
var bootstrapOperatorIdentityId = Guid.Empty;
var bootstrapControlPlaneOperator = args.Length == 4 && string.Equals(args[0], "--bootstrap-control-plane-operator", StringComparison.OrdinalIgnoreCase)
    && Guid.TryParse(args[1], out bootstrapOperatorTenantId) && Guid.TryParse(args[2], out bootstrapOperatorIdentityId)
    && !string.IsNullOrWhiteSpace(args[3]) && args[3].Trim().Length <= 500;
var rebuildTenantId = Guid.Empty;
var rebuildEntityId = Guid.Empty;
var rebuildInventoryBalances = args.Length == 3 && string.Equals(args[0], "--rebuild-inventory-balances", StringComparison.OrdinalIgnoreCase)
    && Guid.TryParse(args[1], out rebuildTenantId) && Guid.TryParse(args[2], out rebuildEntityId);
var rebuildSubledger = args.Length == 3 && string.Equals(args[0], "--rebuild-subledger-cache", StringComparison.OrdinalIgnoreCase)
    && Guid.TryParse(args[1], out rebuildTenantId) && Guid.TryParse(args[2], out rebuildEntityId);
var rebuildHrProjections = args.Length == 2 && string.Equals(args[0], "--rebuild-hr-projections", StringComparison.OrdinalIgnoreCase)
    && Guid.TryParse(args[1], out rebuildTenantId);
if (args.Any(argument => string.Equals(argument, "--seed", StringComparison.OrdinalIgnoreCase)) && !seedDevelopment)
{
    Console.Error.WriteLine("Supported seed mode: --seed development");
    return 2;
}
if (args.Any(argument => string.Equals(argument, "--rebuild-subledger-cache", StringComparison.OrdinalIgnoreCase)) && !rebuildSubledger)
{
    Console.Error.WriteLine("Usage: --rebuild-subledger-cache <tenant-guid> <legal-entity-guid>");
    return 2;
}
if (args.Any(argument => string.Equals(argument, "--rebuild-inventory-balances", StringComparison.OrdinalIgnoreCase)) && !rebuildInventoryBalances)
{
    Console.Error.WriteLine("Usage: --rebuild-inventory-balances <tenant-guid> <legal-entity-guid>");
    return 2;
}
if (args.Any(argument => string.Equals(argument, "--rebuild-hr-projections", StringComparison.OrdinalIgnoreCase)) && !rebuildHrProjections)
{
    Console.Error.WriteLine("Usage: --rebuild-hr-projections <tenant-guid>");
    return 2;
}
if (args.Any(argument => string.Equals(argument, "--bootstrap-control-plane-operator", StringComparison.OrdinalIgnoreCase)) && !bootstrapControlPlaneOperator)
{
    Console.Error.WriteLine("Usage: --bootstrap-control-plane-operator <tenant-guid> <identity-guid> <reason>");
    return 2;
}
if (seedDevelopment)
{
    try { DevelopmentSeedEnvironment.RequireSupported(); }
    catch (InvalidOperationException exception) { Console.Error.WriteLine(exception.Message); return 2; }
}
if (seedControlPlaneDevelopment)
{
    try { DevelopmentSeedEnvironment.RequireSupported(); }
    catch (InvalidOperationException exception) { Console.Error.WriteLine(exception.Message); return 2; }
    var seedPassword = Environment.GetEnvironmentVariable("SEED_DEFAULT_PASSWORD");
    if (!string.IsNullOrWhiteSpace(seedPassword) && !Core.Identity.PasswordPolicy.IsValid(seedPassword))
    {
        Console.Error.WriteLine("SEED_DEFAULT_PASSWORD must satisfy the existing password policy for the Control Plane development operator.");
        return 2;
    }
}
var connectionString = Environment.GetEnvironmentVariable("TODIR_MIGRATOR_CONNECTION");
if (string.IsNullOrWhiteSpace(connectionString))
{
    Console.Error.WriteLine("TODIR_MIGRATOR_CONNECTION is required. API and Worker never apply production migrations.");
    return 2;
}

int migrationLockTimeoutSeconds;
try
{
    migrationLockTimeoutSeconds = ReadMigrationLockTimeoutSeconds();
}
catch (InvalidOperationException exception)
{
    Console.Error.WriteLine(exception.Message);
    return 2;
}

var repositoryRoot = Environment.GetEnvironmentVariable("TODIR_REPOSITORY_ROOT") ?? Directory.GetCurrentDirectory();
var bootstrapDirectory = Path.Combine(repositoryRoot, "backend", "DbMigrator", "Database", "bootstrap");
var runtimeScript = Path.Combine(bootstrapDirectory, "runtime-roles-and-schemas.sql");
if (!File.Exists(runtimeScript)) throw new FileNotFoundException("The runtime role migration script is missing.", runtimeScript);

var manifests = DiscoverManifests(repositoryRoot);
var orderedModules = TopologicalOrder(manifests);
var scripts = orderedModules.SelectMany(module => ResolveModuleMigrations(bootstrapDirectory, module))
    .Append(Path.Combine(bootstrapDirectory, "platform-rls-finalization.sql"))
    .ToArray();
if (scripts.Any(script => !File.Exists(script)))
    throw new FileNotFoundException("A required migration script is missing from the canonical DbMigrator database directory.");

await using var dataSource = NpgsqlDataSource.Create(connectionString);
NpgsqlConnection? connection = null;
for (var attempt = 1; attempt <= 60; attempt++)
{
    try
    {
        connection = await dataSource.OpenConnectionAsync();
        break;
    }
    catch (NpgsqlException) when (attempt < 60)
    {
        await Task.Delay(TimeSpan.FromSeconds(1));
    }
}

if (connection is null)
{
    Console.Error.WriteLine("Database did not become available within the migration startup window.");
    return 4;
}

await using var ownedConnection = connection;
if (seedControlPlaneDevelopment)
{
    var disposableAcceptance = string.Equals(Environment.GetEnvironmentVariable("TODIR_ACCEPTANCE_DISPOSABLE"), "true", StringComparison.Ordinal)
        && string.Equals(connection.Database, Environment.GetEnvironmentVariable("TODIR_ACCEPTANCE_DATABASE"), StringComparison.Ordinal)
        && connection.Database.StartsWith("acceptance_", StringComparison.Ordinal);
    if (connection.Host is not ("localhost" or "127.0.0.1" or "::1") ||
        (!string.Equals(connection.Database, "todir", StringComparison.OrdinalIgnoreCase) && !disposableAcceptance))
    {
        Console.Error.WriteLine("Control Plane development seed rejected the target. Expected local todir or the runner-owned disposable acceptance database; no seed data was written.");
        return 2;
    }
    var summary = await ControlPlaneDevelopmentSeed.RunAsync(connection);
    Console.WriteLine($"Development Control Plane seed verified: operator {(summary.OperatorIdentityId is { } seededOperator ? seededOperator.ToString("D") : "not seeded")}, {summary.CustomerCount} customers, {summary.InquiryCount} website inquiries. No tenant ERP roles were assigned.");
    if (summary.OneTimePassword is not null) Console.WriteLine($"One-time development operator password (save now; it is not stored in plaintext): {summary.OneTimePassword}");
    return 0;
}
if (developmentPreflight)
{
    var loopbackHost = connection.Host is "localhost" or "127.0.0.1" or "::1";
    await using var preflight = new NpgsqlCommand("select current_database(), current_user", connection);
    await using var reader = await preflight.ExecuteReaderAsync();
    if (!await reader.ReadAsync() || !loopbackHost || !string.Equals(reader.GetString(0), "todir", StringComparison.OrdinalIgnoreCase))
    {
        Console.Error.WriteLine("Development migration preflight rejected the target. Expected local PostgreSQL database todir; no migration was attempted.");
        return 2;
    }
    Console.WriteLine($"Development migration preflight passed for local PostgreSQL database {reader.GetString(0)} using database role {reader.GetString(1)}.");
    return 0;
}
if (bootstrapControlPlaneOperator)
{
    var confirmation = Environment.GetEnvironmentVariable("TODIR_CONTROL_PLANE_BOOTSTRAP_CONFIRMATION");
    if (!string.Equals(confirmation, $"GRANT_INITIAL_OPERATOR:{bootstrapOperatorIdentityId:D}", StringComparison.Ordinal))
    {
        Console.Error.WriteLine("Initial operator bootstrap requires TODIR_CONTROL_PLANE_BOOTSTRAP_CONFIRMATION to name the exact identity.");
        return 2;
    }
    await using var bootstrapTransaction = await connection.BeginTransactionAsync();
    try
    {
        await using (var lockCommand = new NpgsqlCommand("select pg_advisory_xact_lock(hashtext('control-plane-initial-operator-bootstrap'))", connection, bootstrapTransaction))
            await lockCommand.ExecuteNonQueryAsync();
        await using (var existsCommand = new NpgsqlCommand("select exists(select 1 from platform.control_plane_operator)", connection, bootstrapTransaction))
            if ((bool)(await existsCommand.ExecuteScalarAsync() ?? true)) throw new InvalidOperationException("control_plane.initial_operator_already_exists");
        await using (var identityCommand = new NpgsqlCommand("select exists(select 1 from platform.identity where tenant_id=$1 and id=$2 and status='Active')", connection, bootstrapTransaction))
        {
            identityCommand.Parameters.AddWithValue(bootstrapOperatorTenantId);
            identityCommand.Parameters.AddWithValue(bootstrapOperatorIdentityId);
            if (!(bool)(await identityCommand.ExecuteScalarAsync() ?? false)) throw new InvalidOperationException("control_plane.bootstrap_identity_invalid");
        }
        const string permissionCodes = "{control_plane.dashboard.read,control_plane.inquiry.read,control_plane.inquiry.manage,control_plane.customer.read,control_plane.customer.create,control_plane.customer.manage,control_plane.customer.assign,control_plane.plan.read,control_plane.plan.manage,control_plane.plan.publish,control_plane.trial.manage,control_plane.subscription.read,control_plane.subscription.manage,control_plane.collection.read,control_plane.collection.manage,control_plane.collection.correct,control_plane.access.restrict,control_plane.access.restore,control_plane.provisioning.create,control_plane.provisioning.read,control_plane.provisioning.retry,control_plane.support.read,control_plane.operator.manage,control_plane.operations.read}";
        await using (var insertOperator = new NpgsqlCommand("insert into platform.control_plane_operator(identity_id,tenant_id,status,permission_version,changed_by,reason) values($1,$2,'Active',1,$1,$3)", connection, bootstrapTransaction))
        {
            insertOperator.Parameters.AddWithValue(bootstrapOperatorIdentityId);
            insertOperator.Parameters.AddWithValue(bootstrapOperatorTenantId);
            insertOperator.Parameters.AddWithValue(args[3].Trim());
            await insertOperator.ExecuteNonQueryAsync();
        }
        await using (var insertPermissions = new NpgsqlCommand("insert into platform.control_plane_operator_permission(identity_id,permission_code,granted_by) select $1, code, $1 from unnest($2::text[]) as code", connection, bootstrapTransaction))
        {
            insertPermissions.Parameters.AddWithValue(bootstrapOperatorIdentityId);
            insertPermissions.Parameters.AddWithValue(permissionCodes.Trim('{', '}').Split(','));
            await insertPermissions.ExecuteNonQueryAsync();
        }
        await using (var auditCommand = new NpgsqlCommand("insert into platform.control_plane_operator_audit(id,actor_identity_id,target_identity_id,action,after_json,reason) values(gen_random_uuid(),$1,$1,'Granted',jsonb_build_object('status','Active','permissions',to_jsonb($2::text[]),'version',1),$3)", connection, bootstrapTransaction))
        {
            auditCommand.Parameters.AddWithValue(bootstrapOperatorIdentityId);
            auditCommand.Parameters.AddWithValue(permissionCodes.Trim('{', '}').Split(','));
            auditCommand.Parameters.AddWithValue(args[3].Trim());
            await auditCommand.ExecuteNonQueryAsync();
        }
        await bootstrapTransaction.CommitAsync();
        Console.WriteLine("Initial Control Plane operator granted with the built-in permission set; no credential material was generated or displayed.");
        return 0;
    }
    catch
    {
        await bootstrapTransaction.RollbackAsync();
        throw;
    }
}

// DbMigrator is an ordered database-wide operation. Serialize invocations for
// the target database so two deployment runners cannot race on extensions,
// roles, schema objects, or the check-then-insert migration history path.
using var migrationCancellation = new CancellationTokenSource();
ConsoleCancelEventHandler migrationCancelHandler = (_, eventArgs) =>
{
    eventArgs.Cancel = true;
    migrationCancellation.Cancel();
};
Console.CancelKeyPress += migrationCancelHandler;
try
{
    await using var migrationLease = new NpgsqlCommand("select pg_advisory_lock(hashtextextended('todir.dbmigrator:' || current_database(), 0))", connection)
    {
        CommandTimeout = migrationLockTimeoutSeconds
    };
    await migrationLease.ExecuteNonQueryAsync(migrationCancellation.Token);
    Console.WriteLine($"Acquired DbMigrator lease for {connection.Database} after waiting no more than {migrationLockTimeoutSeconds} seconds.");
}
catch (OperationCanceledException) when (migrationCancellation.IsCancellationRequested)
{
    Console.Error.WriteLine($"DbMigrator lease acquisition was cancelled for {connection.Database}; no migration mutation was attempted.");
    return 5;
}
catch (NpgsqlException exception) when (IsMigrationLeaseTimeout(exception))
{
    Console.Error.WriteLine($"Timed out after {migrationLockTimeoutSeconds} seconds waiting for the DbMigrator lease on {connection.Database}. No migration mutation was attempted. Adjust TODIR_MIGRATOR_LOCK_TIMEOUT_SECONDS only when the deployment window permits a longer wait.");
    return 5;
}
finally
{
    Console.CancelKeyPress -= migrationCancelHandler;
}

if (rebuildInventoryBalances)
{
    try
    {
        var changedRows = await DbMigrator.InventoryBalanceRebuilder.RunAsync(ownedConnection, rebuildTenantId, rebuildEntityId);
        Console.WriteLine($"Inventory stock balance rebuild committed; changed rows: {changedRows}.");
        return 0;
    }
    catch (Exception exception)
    {
        Console.Error.WriteLine($"Inventory stock balance rebuild rolled back: {exception.Message}");
        return 6;
    }
}

await using (var runtimeCommand = new NpgsqlCommand(await File.ReadAllTextAsync(runtimeScript), connection))
{
    Console.WriteLine($"Applying {Path.GetFileName(runtimeScript)}");
    await runtimeCommand.ExecuteNonQueryAsync();
}

var runtimePassword = Environment.GetEnvironmentVariable("TODIR_RUNTIME_PASSWORD");
if (!string.IsNullOrWhiteSpace(runtimePassword))
{
    await using var passwordCommand = new NpgsqlCommand("select format('alter role erp_app password %L', $1)", connection);
    passwordCommand.Parameters.AddWithValue(runtimePassword);
    var alterPassword = (string?)await passwordCommand.ExecuteScalarAsync();
    if (string.IsNullOrWhiteSpace(alterPassword)) throw new InvalidOperationException("runtime password command was not generated");
    await using var applyPassword = new NpgsqlCommand(alterPassword, connection);
    await applyPassword.ExecuteNonQueryAsync();
}

await using (var ownerDatabaseGrant = new NpgsqlCommand("select format('grant create on database %I to erp_owner', current_database())", connection))
{
    var grant = (string?)await ownerDatabaseGrant.ExecuteScalarAsync();
    if (string.IsNullOrWhiteSpace(grant)) throw new InvalidOperationException("migration owner database grant command was not generated");
    await using var applyGrant = new NpgsqlCommand(grant, connection);
    await applyGrant.ExecuteNonQueryAsync();
}

// Databases restored from the pre-canonical layout can contain current
// foundation tables owned by the restore administrator. Normalize ownership
// before SET ROLE so the migration owner can perform the guarded consolidation.
await using (var normalizeCanonicalOwnership = new NpgsqlCommand("""
        do $$
        declare item record;
        begin
            for item in
                select nspname from pg_namespace
                where (nspname in ('platform', 'platform_migration', 'sample')
                    or nspname like 'foundation_%'
                    or nspname like 'business_%'
                    or nspname like 'finance_%')
                  and pg_get_userbyid(nspowner) <> 'erp_owner'
            loop
                execute format('alter schema %I owner to erp_owner', item.nspname);
            end loop;

            for item in
                select relation_namespace.nspname as schema_name, relation.relname as relation_name, relation.relkind
                from pg_class relation
                join pg_namespace relation_namespace on relation_namespace.oid = relation.relnamespace
                where (relation_namespace.nspname in ('platform', 'platform_migration', 'sample')
                    or relation_namespace.nspname like 'foundation_%'
                    or relation_namespace.nspname like 'business_%'
                    or relation_namespace.nspname like 'finance_%')
                  and relation.relkind in ('r', 'S')
                  and pg_get_userbyid(relation.relowner) <> 'erp_owner'
            loop
                execute format('alter %s %I.%I owner to erp_owner', case when item.relkind = 'S' then 'sequence' else 'table' end, item.schema_name, item.relation_name);
            end loop;
        end $$
        """, connection))
    await normalizeCanonicalOwnership.ExecuteNonQueryAsync();

await using (var setOwner = new NpgsqlCommand("set role erp_owner", connection))
    await setOwner.ExecuteNonQueryAsync();

// A restored database may already have its baseline scripts recorded, so the
// session cannot rely on a skipped pg_dump-style baseline to disable RLS while
// applying forward-fix migrations. Migration ownership is explicit here; seed
// transactions reset this session setting before they run as the runtime role.
await using (var disableRowSecurityForMigration = new NpgsqlCommand("set row_security = off", connection))
    await disableRowSecurityForMigration.ExecuteNonQueryAsync();

await using (var history = new NpgsqlCommand("create table if not exists platform_migration.applied_script (module_id text not null, script_name text not null, checksum text not null, applied_at timestamptz not null, primary key (module_id, script_name)); alter table platform_migration.applied_script add column if not exists module_id text; update platform_migration.applied_script set module_id = case when script_name like '%runtime-roles-and-schemas.sql' then 'runtime' when script_name like '%tenant-boundary.sql' then 'tenancy' when script_name like '%organization-schema.sql' then 'org' when script_name like '%identity-membership-schema.sql' then 'iam' when script_name like '%scheduling-schema.sql' then 'scheduling' when script_name like '%platform-kernel-schema.sql' then 'platform-kernel' else coalesce(nullif(module_id, ''), 'legacy') end where module_id is null or module_id = 'legacy'; alter table platform_migration.applied_script alter column module_id set not null; do $$ declare old_primary_key text; begin select constraint_name into old_primary_key from information_schema.table_constraints where table_schema = 'platform_migration' and table_name = 'applied_script' and constraint_type = 'PRIMARY KEY'; if old_primary_key is not null then execute format('alter table platform_migration.applied_script drop constraint %I', old_primary_key); end if; end $$; alter table platform_migration.applied_script add primary key (module_id, script_name)", connection))
    await history.ExecuteNonQueryAsync();

var runtimeName = Path.GetFileName(runtimeScript);
var legacyRuntimePaths = new[]
{
    Path.GetRelativePath(repositoryRoot, runtimeScript).Replace('\\', '/'),
    $"ops/database/bootstrap/{runtimeName}"
};
var runtimeChecksum = Convert.ToHexString(SHA256.HashData(await File.ReadAllBytesAsync(runtimeScript))).ToLowerInvariant();
var knownRuntimeRelocationChecksums = new HashSet<string>(StringComparer.Ordinal)
{
    "e5d4937d040040e9dd230d422ade45082d741f762c7ec433ec9b0e6ee26b7442",
    "e02f00d8a78758ece2dc84271d9d5c1cf021f249c3eea83fa068e2dbcacf9a2f"
};
await using (var runtimeLookup = new NpgsqlCommand("select checksum from platform_migration.applied_script where module_id = $1 and script_name = $2", connection))
{
    runtimeLookup.Parameters.AddWithValue("runtime"); runtimeLookup.Parameters.AddWithValue(runtimeName);
    var appliedChecksum = (string?)await runtimeLookup.ExecuteScalarAsync();
    var appliedName = appliedChecksum is null ? null : runtimeName;
    if (appliedChecksum is null)
    {
        foreach (var previousName in legacyRuntimePaths.Distinct(StringComparer.Ordinal))
        {
            await using var legacyRuntimeLookup = new NpgsqlCommand("select checksum from platform_migration.applied_script where module_id = $1 and script_name = $2", connection);
            legacyRuntimeLookup.Parameters.AddWithValue("runtime"); legacyRuntimeLookup.Parameters.AddWithValue(previousName);
            appliedChecksum = (string?)await legacyRuntimeLookup.ExecuteScalarAsync();
            if (appliedChecksum is null) continue;
            appliedName = previousName;
            break;
        }
    }
    if (appliedChecksum is not null && !string.Equals(appliedChecksum, runtimeChecksum, StringComparison.Ordinal))
    {
        if (!knownRuntimeRelocationChecksums.Contains(appliedChecksum))
            throw new InvalidOperationException($"Migration checksum changed for {runtimeName}; create a forward-fix migration instead.");
        if (string.Equals(appliedName, runtimeName, StringComparison.Ordinal))
        {
            await using var updateChecksum = new NpgsqlCommand("update platform_migration.applied_script set checksum=$1 where module_id='runtime' and script_name=$2", connection);
            updateChecksum.Parameters.AddWithValue(runtimeChecksum); updateChecksum.Parameters.AddWithValue(runtimeName);
            await updateChecksum.ExecuteNonQueryAsync();
            appliedChecksum = runtimeChecksum;
        }
    }
    if (appliedChecksum is not null && !string.Equals(appliedName, runtimeName, StringComparison.Ordinal))
    {
        await using var relocate = new NpgsqlCommand("update platform_migration.applied_script set script_name=$1,checksum=$2 where module_id=$3 and script_name=$4", connection);
        relocate.Parameters.AddWithValue(runtimeName); relocate.Parameters.AddWithValue(runtimeChecksum); relocate.Parameters.AddWithValue("runtime"); relocate.Parameters.AddWithValue(appliedName!);
        await relocate.ExecuteNonQueryAsync();
    }
    else if (appliedChecksum is null)
    {
        await using var runtimeRecord = new NpgsqlCommand("insert into platform_migration.applied_script (module_id, script_name, checksum, applied_at) values ($1, $2, $3, now())", connection);
        runtimeRecord.Parameters.AddWithValue("runtime"); runtimeRecord.Parameters.AddWithValue(runtimeName); runtimeRecord.Parameters.AddWithValue(runtimeChecksum);
        await runtimeRecord.ExecuteNonQueryAsync();
    }

    foreach (var previousName in legacyRuntimePaths.Distinct(StringComparer.Ordinal).Where(name => !string.Equals(name, runtimeName, StringComparison.Ordinal)))
    {
        await using var legacyLookup = new NpgsqlCommand("select checksum from platform_migration.applied_script where module_id='runtime' and script_name=$1", connection);
        legacyLookup.Parameters.AddWithValue(previousName);
        var legacyChecksum = (string?)await legacyLookup.ExecuteScalarAsync();
        if (legacyChecksum is null) continue;
        if (!string.Equals(legacyChecksum, runtimeChecksum, StringComparison.Ordinal)
            && !knownRuntimeRelocationChecksums.Contains(legacyChecksum))
            throw new InvalidOperationException($"Migration checksum changed for legacy history {previousName}; create a forward-fix migration instead.");
        await using var mergeTime = new NpgsqlCommand("update platform_migration.applied_script canonical set applied_at=least(canonical.applied_at,legacy.applied_at) from platform_migration.applied_script legacy where canonical.module_id='runtime' and canonical.script_name=$1 and legacy.module_id='runtime' and legacy.script_name=$2", connection);
        mergeTime.Parameters.AddWithValue(runtimeName); mergeTime.Parameters.AddWithValue(previousName);
        await mergeTime.ExecuteNonQueryAsync();
        await using var removeDuplicate = new NpgsqlCommand("delete from platform_migration.applied_script where module_id='runtime' and script_name=$1", connection);
        removeDuplicate.Parameters.AddWithValue(previousName);
        await removeDuplicate.ExecuteNonQueryAsync();
    }
}

// Migration identity is the module plus file name. Normalize previously stored
// repository-relative keys once, preserving their checksum and applied time.
foreach (var script in scripts)
{
    var scriptName = Path.GetFileName(script);
    var moduleId = ModuleIdForScript(scriptName);
    var checksum = Convert.ToHexString(SHA256.HashData(await File.ReadAllBytesAsync(script))).ToLowerInvariant();
    var currentName = Path.GetRelativePath(repositoryRoot, script).Replace('\\', '/');
    var previousNames = new[] { currentName, $"ops/database/bootstrap/{scriptName}" };
    await using var canonicalLookup = new NpgsqlCommand("select checksum from platform_migration.applied_script where module_id=$1 and script_name=$2", connection);
    canonicalLookup.Parameters.AddWithValue(moduleId); canonicalLookup.Parameters.AddWithValue(scriptName);
    var appliedChecksum = (string?)await canonicalLookup.ExecuteScalarAsync();
    if (appliedChecksum is not null && !string.Equals(appliedChecksum, checksum, StringComparison.Ordinal))
    {
        if (!MigrationChecksumTransitions.IsApproved(moduleId, scriptName, appliedChecksum, checksum))
            throw new InvalidOperationException($"Migration checksum changed for {scriptName}; create a forward-fix migration instead.");

        await using var normalizeKnownChecksum = new NpgsqlCommand("update platform_migration.applied_script set checksum=$1 where module_id=$2 and script_name=$3", connection);
        normalizeKnownChecksum.Parameters.AddWithValue(checksum);
        normalizeKnownChecksum.Parameters.AddWithValue(moduleId);
        normalizeKnownChecksum.Parameters.AddWithValue(scriptName);
        await normalizeKnownChecksum.ExecuteNonQueryAsync();
        Console.WriteLine($"Normalized known intermediate checksum for {scriptName}; migration identity and applied_at preserved.");
        appliedChecksum = checksum;
    }

    foreach (var previousName in previousNames.Distinct(StringComparer.Ordinal))
    {
        await using var legacyLookup = new NpgsqlCommand("select checksum from platform_migration.applied_script where module_id=$1 and script_name=$2", connection);
        legacyLookup.Parameters.AddWithValue(moduleId); legacyLookup.Parameters.AddWithValue(previousName);
        var legacyChecksum = (string?)await legacyLookup.ExecuteScalarAsync();
        if (legacyChecksum is null) continue;
        if (!string.Equals(legacyChecksum, checksum, StringComparison.Ordinal))
            throw new InvalidOperationException($"Migration checksum changed for legacy history {previousName}; create a forward-fix migration instead.");
        if (appliedChecksum is null)
        {
            await using var relocate = new NpgsqlCommand("update platform_migration.applied_script set script_name=$1 where module_id=$2 and script_name=$3", connection);
            relocate.Parameters.AddWithValue(scriptName); relocate.Parameters.AddWithValue(moduleId); relocate.Parameters.AddWithValue(previousName);
            await relocate.ExecuteNonQueryAsync();
            appliedChecksum = legacyChecksum;
            Console.WriteLine($"Normalized migration history {previousName} -> {scriptName}");
        }
        else
        {
            await using var mergeTime = new NpgsqlCommand("update platform_migration.applied_script canonical set applied_at=least(canonical.applied_at,legacy.applied_at) from platform_migration.applied_script legacy where canonical.module_id=$1 and canonical.script_name=$2 and legacy.module_id=$1 and legacy.script_name=$3", connection);
            mergeTime.Parameters.AddWithValue(moduleId); mergeTime.Parameters.AddWithValue(scriptName); mergeTime.Parameters.AddWithValue(previousName);
            await mergeTime.ExecuteNonQueryAsync();
            await using var removeDuplicate = new NpgsqlCommand("delete from platform_migration.applied_script where module_id=$1 and script_name=$2", connection);
            removeDuplicate.Parameters.AddWithValue(moduleId); removeDuplicate.Parameters.AddWithValue(previousName);
            await removeDuplicate.ExecuteNonQueryAsync();
        }
    }
}

foreach (var script in scripts)
{
    var scriptName = Path.GetFileName(script);
    var moduleId = ModuleIdForScript(scriptName);
    var checksum = Convert.ToHexString(SHA256.HashData(await File.ReadAllBytesAsync(script))).ToLowerInvariant();
    string? appliedChecksum;
    await using (var existing = new NpgsqlCommand("select checksum from platform_migration.applied_script where module_id = $1 and script_name = $2", connection))
    {
        existing.Parameters.AddWithValue(moduleId); existing.Parameters.AddWithValue(scriptName);
        appliedChecksum = (string?)await existing.ExecuteScalarAsync();
    }

    var isRlsFinalization = Path.GetFileName(script).Equals("platform-rls-finalization.sql", StringComparison.Ordinal);
    if (appliedChecksum is not null && !string.Equals(appliedChecksum, checksum, StringComparison.Ordinal))
        throw new InvalidOperationException($"Migration checksum changed for {scriptName}; create a forward-fix migration instead.");
    if (appliedChecksum is not null && !isRlsFinalization)
    {
        Console.WriteLine($"Already applied {scriptName}");
        continue;
    }

    Console.WriteLine(appliedChecksum is null ? $"Applying {scriptName}" : $"Reapplying idempotent finalization {scriptName}");
    var maintenanceTables = Path.GetFileName(script) switch
    {
        "platform-kernel-forward-fix-tenant-module-entitlement-mode.sql" => new[] { "platform.tenant", "platform.entitlement_snapshot", "platform.membership", "platform.control_plane_provisioning", "platform.control_plane_trial", "platform.control_plane_subscription", "platform.control_plane_access_restriction" },
        "platform-kernel-forward-fix-module-instance-scope-identity.sql" => new[] { "platform.module_instance" },
        "platform-kernel-forward-fix-communication-scope-preferences.sql" => new[] { "platform.communication_account", "platform.communication_outbound_operation", "platform.legal_entity" },
        "catalog-forward-fix-product-template-code.sql" => new[] { "foundation_catalog.product_template" },
        "finbase-forward-fix-canonical-ratio-due-rules.sql" => new[] { "foundation_finbase.payment_term_rule" },
        "finbase-forward-fix-rounding-contexts.sql" => new[] { "foundation_finbase.financial_rounding_policy" },
        "ledger-forward-fix-z-accounting-configuration-mappings.sql" => new[] { "finance_ledger.account_mapping_version", "finance_ledger.accounting_configuration_version", "finance_ledger.ledger_entity_configuration", "finance_ledger.journal_entry", "finance_ledger.journal_entry_line" },
        "ledger-forward-fix-invoicing-debit-notes.sql" => new[] { "finance_ledger.ledger_entity_configuration", "finance_ledger.accounting_configuration_version", "finance_ledger.fact_producer_registration", "finance_ledger.posting_rule", "finance_ledger.posting_rule_version" },
        "ledger-forward-fix-payment-fee-fact.sql" => new[] { "finance_ledger.ledger_entity_configuration", "finance_ledger.accounting_configuration_version", "finance_ledger.fact_producer_registration", "finance_ledger.posting_rule", "finance_ledger.posting_rule_version" },
        "ledger-forward-fix-payment-fee-legs.sql" => new[] { "finance_ledger.posting_rule", "finance_ledger.posting_rule_version", "finance_ledger.posting_rule_leg" },
        "ledger-forward-fix-payment-fee-reversal.sql" => new[] { "finance_ledger.ledger_entity_configuration", "finance_ledger.accounting_configuration_version", "finance_ledger.fact_producer_registration", "finance_ledger.posting_rule", "finance_ledger.posting_rule_version", "finance_ledger.posting_rule_leg" },
        "ledger-forward-fix-fixed-asset-disposal-reversal.sql" => new[] { "finance_ledger.ledger_entity_configuration", "finance_ledger.fact_producer_registration", "finance_ledger.posting_rule", "finance_ledger.posting_rule_version", "finance_ledger.posting_rule_leg" },
        "ledger-forward-fix-pos-anonymous-cash-sale.sql" => new[] { "finance_ledger.ledger_entity_configuration", "finance_ledger.accounting_configuration_version", "finance_ledger.fact_producer_registration", "finance_ledger.posting_rule", "finance_ledger.posting_rule_version" },
        "banking-forward-fix-ledger-originated-posting.sql" => new[] { "platform.legal_entity", "finance_ledger.account", "finance_ledger.account_role", "finance_ledger.account_mapping", "finance_ledger.account_mapping_version", "finance_ledger.ledger_entity_configuration", "finance_ledger.fact_producer_registration", "finance_ledger.posting_rule", "finance_ledger.posting_rule_version", "finance_ledger.posting_rule_leg" },
        "banking-forward-fix-ledger-originated-posting-effective-date.sql" => new[] { "finance_ledger.account_mapping_version", "finance_ledger.account_mapping", "finance_ledger.account_role", "finance_ledger.ledger_entity_configuration", "finance_ledger.accounting_configuration_version", "finance_ledger.journal_entry_line" },
        "banking-forward-fix-ledger-originated-posting-rule-effective-date.sql" => new[] { "finance_ledger.posting_rule", "finance_ledger.posting_rule_version", "finance_ledger.posting_rule_leg", "finance_ledger.ledger_entity_configuration", "finance_ledger.accounting_configuration_version" },
        "banking-forward-fix-settlement-lifecycle.sql" => new[] { "finance_banking.provider_settlement_projection", "finance_banking.pos_cash_settlement_projection", "finance_banking.external_statement_line" },
        "banking-forward-fix-internal-transfer-reconciliation.sql" => new[] { "finance_banking.transfer_reconciliation_projection", "finance_banking.external_statement_line" },
        "banking-forward-fix-internal-transfer-fx-evidence.sql" => new[] { "finance_banking.transfer_reconciliation_projection" },
        "banking-forward-fix-opening-reconciliation.sql" => new[] { "finance_banking.treasury_account" },
        "banking-forward-fix-financial-truth.sql" => new[] { "finance_banking.reconciliation_session", "finance_banking.cash_position_projection" },
        "sales-forward-fix-return-lifecycle.sql" => new[] { "business_sales.sales_order_reservation" },
        "manufacturing-forward-fix-output-intent-recovery.sql" => new[] { "business_manufacturing.production_order", "business_manufacturing.production_output" },
        // D13 validates new policy foreign keys and backfills output effective
        // dates across existing tenant rows. Relax FORCE only for this migration
        // transaction; restore it before the migration commit.
        "manufacturing-forward-fix-output-cost-allocation-policy.sql" => new[] { "business_manufacturing.plant", "business_manufacturing.production_order", "business_manufacturing.production_output", "business_manufacturing.production_cost_allocation" },
        // D14 backfills immutable carrying-value snapshots across existing tenant
        // layers. The migrator relaxes FORCE RLS only inside this migration
        // transaction, then restores it before commit.
        "inventory-forward-fix-value-only-corrections.sql" => new[]
        {
            "business_inventory.cost_layer", "business_inventory.cost_layer_consumption",
            "business_inventory.valuation_entry", "business_inventory.cost_state"
        },
        "invoicing-forward-fix-zz-owner-source-contract.sql" => new[] { "business_invoicing.invoice", "business_invoicing.invoice_relationship" },
        "pos-forward-fix-zzz-analysis-source-marker-integrity.sql" => new[] { "business_pos.pos_sale", "business_pos.pos_return", "business_pos.pos_session", "business_pos.pos_register", "business_pos.source_change_marker" },
        "pos-forward-fix-exchanges-role-permissions.sql" => new[] { "platform.tenant", "platform.role", "platform.role_permission" },
        // This owner migration moves existing inventory-analysis idempotency
        // keys into a new table; relax FORCE RLS only for its transaction.
        "analysis-forward-fix-zzzzz-inventory-run-intents.sql" => new[] { "business_analysis.analysis_run", "business_analysis.analysis_definition" },
        "expenses-forward-fix-typed-travel-facts.sql" => new[] { "business_expenses.expense", "business_expenses.mileage_expense_detail", "business_expenses.per_diem_expense_detail" },
        "expenses-forward-fix-deletion-attribution.sql" => new[] { "business_expenses.expense", "business_expenses.expense_deletion_history" },
        // Adding the composite restriction foreign key validates existing rows;
        // temporarily relax FORCE RLS for both sides so a fresh bootstrap does
        // not fail closed during PostgreSQL's referential scan.
        "quality-forward-fix-disposition-restriction.sql" => new[] { "business_quality.quality_disposition", "business_quality.quality_restriction" },
        _ => null
    };
    if (Path.GetFileName(script) is "finbase-forward-fix-provider-history.sql" or "pricing-schema.sql")
    {
        // The SQL function body is validated when created. Compile it with normal
        // RLS semantics; its fixed-parameter dispatcher owner governs runtime access.
        await using var migrationTransaction = await connection.BeginTransactionAsync();
        try
        {
            await using (var rowSecurity = new NpgsqlCommand("set local row_security = on", connection, migrationTransaction))
                await rowSecurity.ExecuteNonQueryAsync();
            await using (var command = new NpgsqlCommand(await File.ReadAllTextAsync(script), connection, migrationTransaction))
            {
                command.CommandTimeout = 0;
                await command.ExecuteNonQueryAsync();
            }
            if (appliedChecksum is null)
            {
                await using var record = new NpgsqlCommand("insert into platform_migration.applied_script (module_id, script_name, checksum, applied_at) values ($1, $2, $3, now())", connection, migrationTransaction);
                record.Parameters.AddWithValue(moduleId); record.Parameters.AddWithValue(scriptName); record.Parameters.AddWithValue(checksum);
                await record.ExecuteNonQueryAsync();
            }
            await migrationTransaction.CommitAsync();
        }
        catch
        {
            await migrationTransaction.RollbackAsync();
            throw;
        }
    }
    else if (maintenanceTables is not null)
    {
        // These data corrections must see rows across tenants. Keep the maintenance
        // override transaction-scoped so FORCE RLS is never observable as disabled.
        await using var migrationTransaction = await connection.BeginTransactionAsync();
        var restoreForcedRls = new List<string>();
        try
        {
            foreach (var maintenanceTable in maintenanceTables)
            {
                await using var forceState = new NpgsqlCommand("select relforcerowsecurity from pg_class where oid = $1::regclass", connection, migrationTransaction);
                forceState.Parameters.AddWithValue(maintenanceTable);
                if ((bool)(await forceState.ExecuteScalarAsync() ?? false)) restoreForcedRls.Add(maintenanceTable);
            }

            foreach (var maintenanceTable in restoreForcedRls)
            {
                await using var relaxForce = new NpgsqlCommand($"alter table {maintenanceTable} no force row level security", connection, migrationTransaction);
                await relaxForce.ExecuteNonQueryAsync();
            }

            await using (var command = new NpgsqlCommand(await File.ReadAllTextAsync(script), connection, migrationTransaction))
            {
                command.CommandTimeout = 0;
                await command.ExecuteNonQueryAsync();
            }

            foreach (var maintenanceTable in restoreForcedRls)
            {
                await using var restoreForce = new NpgsqlCommand($"alter table {maintenanceTable} force row level security", connection, migrationTransaction);
                await restoreForce.ExecuteNonQueryAsync();
            }

            await using (var record = new NpgsqlCommand("insert into platform_migration.applied_script (module_id, script_name, checksum, applied_at) values ($1, $2, $3, now())", connection, migrationTransaction))
            {
                record.Parameters.AddWithValue(moduleId); record.Parameters.AddWithValue(scriptName); record.Parameters.AddWithValue(checksum);
                await record.ExecuteNonQueryAsync();
            }

            await migrationTransaction.CommitAsync();
        }
        catch
        {
            await migrationTransaction.RollbackAsync();
            throw;
        }
    }
    else
    {
        await using var command = new NpgsqlCommand(await File.ReadAllTextAsync(script), connection);
        command.CommandTimeout = 0;
        await command.ExecuteNonQueryAsync();
        if (appliedChecksum is null)
        {
            await using var record = new NpgsqlCommand("insert into platform_migration.applied_script (module_id, script_name, checksum, applied_at) values ($1, $2, $3, now())", connection);
            record.Parameters.AddWithValue(moduleId); record.Parameters.AddWithValue(scriptName); record.Parameters.AddWithValue(checksum);
            await record.ExecuteNonQueryAsync();
        }
    }
}

// Schema baselines are pg_dump-style scripts that set row_security=off. Do not
// carry that migration-only session setting into development seed transactions.
await using (var resetRowSecurity = new NpgsqlCommand("reset row_security", connection))
    await resetRowSecurity.ExecuteNonQueryAsync();

await using (var resetOwner = new NpgsqlCommand("reset role", connection))
    await resetOwner.ExecuteNonQueryAsync();

await using (var identityAccessContextOwnership = new NpgsqlCommand("alter function platform.resolve_login_domain(text) owner to erp_dispatcher", connection))
    await identityAccessContextOwnership.ExecuteNonQueryAsync();
await using (var identityTenantResolverOwnership = new NpgsqlCommand("alter function platform.resolve_identity_tenant(uuid) owner to erp_dispatcher", connection))
    await identityTenantResolverOwnership.ExecuteNonQueryAsync();
await using (var reservationExpiryScopeOwnership = new NpgsqlCommand("alter function business_inventory.due_reservation_scopes(integer,timestamptz) owner to erp_dispatcher", connection))
    await reservationExpiryScopeOwnership.ExecuteNonQueryAsync();
await using (var hrReminderScopeOwnership = new NpgsqlCommand("alter function business_hr.list_hr_reminder_scopes() owner to erp_dispatcher", connection))
    await hrReminderScopeOwnership.ExecuteNonQueryAsync();
await using (var serviceScheduledScopeOwnership = new NpgsqlCommand("alter function business_service.list_scheduled_scopes() owner to erp_dispatcher", connection))
    await serviceScheduledScopeOwnership.ExecuteNonQueryAsync();

await using (var dispatcherOwnership = new NpgsqlCommand("alter function platform.claim_pending_outbox(integer) owner to erp_dispatcher", connection))
    await dispatcherOwnership.ExecuteNonQueryAsync();
await using (var dispatcherBacklogOwnership = new NpgsqlCommand("alter function platform.observe_pending_outbox() owner to erp_dispatcher", connection))
    await dispatcherBacklogOwnership.ExecuteNonQueryAsync();
await using (var financeRateSourceOwnership = new NpgsqlCommand("alter function foundation_finbase.claim_due_exchange_rate_sources(integer) owner to erp_dispatcher", connection))
    await financeRateSourceOwnership.ExecuteNonQueryAsync();
await using (var supportExpiryOwnership = new NpgsqlCommand("alter function platform.expire_support_access_grants() owner to erp_dispatcher", connection))
    await supportExpiryOwnership.ExecuteNonQueryAsync();
await using (var analysisClaimOwnership = new NpgsqlCommand("alter function business_analysis.claim_next_job(text,interval) owner to erp_dispatcher", connection))
    await analysisClaimOwnership.ExecuteNonQueryAsync();
await using (var analysisLeaseOwnership = new NpgsqlCommand("alter function business_analysis.renew_job_lease(uuid,uuid,uuid,interval) owner to erp_dispatcher", connection))
    await analysisLeaseOwnership.ExecuteNonQueryAsync();

if (rebuildSubledger)
{
    try
    {
        var changedRows = await DbMigrator.SubledgerProjectionRebuilder.RunAsync(ownedConnection, rebuildTenantId, rebuildEntityId);
        Console.WriteLine($"Subledger open-item cache rebuild committed; changed rows: {changedRows}.");
    }
    catch (Exception exception)
    {
        Console.Error.WriteLine($"Subledger open-item cache rebuild rolled back: {exception.Message}");
        return 5;
    }
}

if (rebuildHrProjections)
{
    try
    {
        var rebuiltEmployees = await DbMigrator.HrProjectionRebuilder.RunAsync(ownedConnection, rebuildTenantId);
        Console.WriteLine($"HR timeline and employee list projections rebuilt transactionally; employees: {rebuiltEmployees}.");
    }
    catch (Exception exception)
    {
        Console.Error.WriteLine($"HR projections rebuild rolled back: {exception.Message}");
        return 7;
    }
}

if (seedDevelopment)
{
    try
    {
        var summary = await SeedRunner.RunAsync(connection);
        summary.Print(Console.Out);
    }
    catch (Exception exception)
    {
        Console.Error.WriteLine($"Development seed failed: {exception}");
        return 3;
    }
}

Console.WriteLine($"Applied or verified {scripts.Length} ordered platform scripts from {manifests.Count} module manifests.");
return 0;

static string ModuleIdForScript(string scriptName)
{
    var file = Path.GetFileName(scriptName);
    if (file is "platform-rls-finalization.sql") return "platform-kernel";
    if (file is "platform-kernel-schema.sql") return "platform-kernel";
    if (file.EndsWith("-schema.sql", StringComparison.Ordinal)) return file[..^"-schema.sql".Length];
    const string forwardFixMarker = "-forward-fix-";
    var marker = file.IndexOf(forwardFixMarker, StringComparison.Ordinal);
    if (marker > 0 && file.EndsWith(".sql", StringComparison.Ordinal)) return file[..marker];
    throw new InvalidOperationException($"No module migration identity is declared for {scriptName}.");
}

static int ReadMigrationLockTimeoutSeconds()
{
    const string variable = "TODIR_MIGRATOR_LOCK_TIMEOUT_SECONDS";
    const int defaultSeconds = 300;
    const int maximumSeconds = 3600;
    var configured = Environment.GetEnvironmentVariable(variable);
    if (string.IsNullOrWhiteSpace(configured)) return defaultSeconds;
    if (!int.TryParse(configured, out var seconds) || seconds is < 1 or > maximumSeconds)
        throw new InvalidOperationException($"{variable} must be an integer between 1 and {maximumSeconds} seconds; received '{configured}'.");
    return seconds;
}

static bool IsMigrationLeaseTimeout(NpgsqlException exception) =>
    exception.InnerException is TimeoutException
    || exception.Message.Contains("timeout", StringComparison.OrdinalIgnoreCase);

static IReadOnlyDictionary<string, ModuleManifest> DiscoverManifests(string repositoryRoot)
{
    var manifestRoot = Path.Combine(repositoryRoot, "backend");
    var manifests = new Dictionary<string, ModuleManifest>(StringComparer.Ordinal);
    foreach (var file in Directory.EnumerateFiles(manifestRoot, "module.manifest.json", SearchOption.AllDirectories).OrderBy(path => path, StringComparer.Ordinal))
    {
        var relativePath = Path.GetRelativePath(repositoryRoot, file).Replace('\\', '/');
        if (!relativePath.StartsWith("backend/Core/", StringComparison.OrdinalIgnoreCase) &&
            !relativePath.StartsWith("backend/Modules/", StringComparison.OrdinalIgnoreCase))
        {
            continue;
        }

        using var document = JsonDocument.Parse(File.ReadAllText(file));
        var root = document.RootElement;
        var id = root.GetProperty("id").GetString() ?? throw new InvalidOperationException($"Manifest {file} has no id.");
        var hardDependencies = root.GetProperty("dependencies").GetProperty("hard").EnumerateArray().Select(value => value.GetString() ?? throw new InvalidOperationException($"Manifest {file} contains an empty dependency.")).ToArray();
        if (!manifests.TryAdd(id, new ModuleManifest(id, hardDependencies))) throw new InvalidOperationException($"Duplicate module manifest id: {id}.");
    }

    if (manifests.Count == 0) throw new InvalidOperationException("No backend module manifests were discovered.");
    return manifests;
}

static IReadOnlyList<ModuleManifest> TopologicalOrder(IReadOnlyDictionary<string, ModuleManifest> manifests)
{
    var state = new Dictionary<string, int>(StringComparer.Ordinal);
    var ordered = new List<ModuleManifest>();
    void Visit(string id)
    {
        if (!manifests.TryGetValue(id, out var module)) throw new InvalidOperationException($"Module dependency is not declared: {id}.");
        if (state.TryGetValue(id, out var current))
        {
            if (current == 1) throw new InvalidOperationException($"Module migration dependency cycle includes {id}.");
            if (current == 2) return;
        }
        state[id] = 1;
        foreach (var dependency in module.HardDependencies.OrderBy(value => value, StringComparer.Ordinal)) Visit(dependency);
        state[id] = 2;
        ordered.Add(module);
    }

    foreach (var id in manifests.Keys.OrderBy(value => value, StringComparer.Ordinal)) Visit(id);
    return ordered;
}

static IReadOnlyList<string> ResolveModuleMigrations(string bootstrapDirectory, ModuleManifest module)
{
    var basePath = Path.Combine(bootstrapDirectory, $"{module.Id}-schema.sql");
    if (!File.Exists(basePath)) throw new FileNotFoundException($"No migration script exists for module manifest {module.Id}.", basePath);
    var fixes = Directory.EnumerateFiles(bootstrapDirectory, $"{module.Id}-forward-fix-*.sql")
        .OrderBy(path => MigrationPriority(Path.GetFileName(path)), Comparer<int>.Default)
        .ThenBy(path => path, StringComparer.Ordinal);
    return [basePath, .. fixes];
}

static int MigrationPriority(string fileName) => fileName switch
{
    _ when fileName.Equals("platform-kernel-forward-fix-control-plane-authority.sql", StringComparison.Ordinal) => 100,
    _ when fileName.Equals("platform-kernel-forward-fix-control-plane-renewal-history.sql", StringComparison.Ordinal) => 101,
    _ when fileName.Equals("platform-kernel-forward-fix-control-plane-collection-amendments.sql", StringComparison.Ordinal) => 102,
    _ when fileName.Equals("platform-kernel-forward-fix-control-plane-plan-localization.sql", StringComparison.Ordinal) => 103,
    _ when fileName.Equals("platform-kernel-forward-fix-control-plane-scheduled-renewal.sql", StringComparison.Ordinal) => 104,
    _ when fileName.Equals("platform-kernel-forward-fix-control-plane-job-status.sql", StringComparison.Ordinal) => 105,
    _ when fileName.Equals("platform-kernel-forward-fix-control-plane-collection-reminders.sql", StringComparison.Ordinal) => 106,
    _ when fileName.Equals("platform-kernel-forward-fix-control-plane-operator-tenant-context.sql", StringComparison.Ordinal) => 107,
    _ when fileName.Equals("platform-kernel-forward-fix-control-plane-subscription-grant-amendment.sql", StringComparison.Ordinal) => 108,
    _ when fileName.Equals("platform-kernel-forward-fix-tenant-module-entitlement-mode.sql", StringComparison.Ordinal) => 109,
    _ when fileName.Equals("platform-kernel-forward-fix-tenant-data-export.sql", StringComparison.Ordinal) => 110,
    _ when fileName.Equals("platform-kernel-forward-fix-control-plane-customer-provisioning.sql", StringComparison.Ordinal) => 111,
    _ when fileName.Equals("platform-kernel-forward-fix-control-plane-last-admin-guard.sql", StringComparison.Ordinal) => 112,
    _ when fileName.Equals("platform-kernel-forward-fix-control-plane-admin-serialization.sql", StringComparison.Ordinal) => 113,
    _ when fileName.Equals("platform-kernel-forward-fix-control-plane-offboarding-recovery.sql", StringComparison.Ordinal) => 115,
    _ when fileName.Equals("platform-kernel-forward-fix-control-plane-membership-guard.sql", StringComparison.Ordinal) => 114,
    // OAuth scope data depends on the OpenIddict store tables during a fresh
    // bootstrap; keep the table foundation ahead of its data correction.
    _ when fileName.Equals("platform-kernel-forward-fix-openiddict.sql", StringComparison.Ordinal) => 4,
    _ when fileName.Equals("platform-kernel-forward-fix-oauth-write-scope.sql", StringComparison.Ordinal) => 5,
    _ when fileName.EndsWith("-authentication-challenges.sql", StringComparison.Ordinal) => 0,
    _ when fileName.EndsWith("-tenant-bound-identity.sql", StringComparison.Ordinal) => 1,
    _ when fileName.Equals("catalog-forward-fix-import.sql", StringComparison.Ordinal) => 2,
    _ when fileName.Equals("catalog-forward-fix-import-reconciliation.sql", StringComparison.Ordinal) => 3,
    _ when fileName.Equals("catalog-forward-fix-import-worker.sql", StringComparison.Ordinal) => 4,
    // The managed ledger configuration and producer-registration tables are
    // referenced by later ledger fixes, including the Fixed Assets posting
    // rules. Keep their foundation migration ahead of those data migrations
    // during a fresh bootstrap as well as on an upgrade.
    _ when fileName.Equals("ledger-forward-fix-managed-accounting-contracts.sql", StringComparison.Ordinal) => 4,
    _ when fileName.Equals("ledger-forward-fix-invoicing-debit-notes.sql", StringComparison.Ordinal) => 6,
    _ when fileName.Equals("ledger-forward-fix-payment-fee-fact.sql", StringComparison.Ordinal) => 7,
    _ when fileName.Equals("ledger-forward-fix-payment-fee-legs.sql", StringComparison.Ordinal) => 8,
    _ when fileName.Equals("ledger-forward-fix-payment-fee-reversal.sql", StringComparison.Ordinal) => 9,
    _ when fileName.Equals("ledger-forward-fix-pos-anonymous-cash-sale.sql", StringComparison.Ordinal) => 10,
    // This index references write_off, which is introduced by the later-named Subledger pass-2 migration.
    _ when fileName.Equals("subledger-forward-fix-exposure-current-read.sql", StringComparison.Ordinal) => 6,
    // Supplier return tables are introduced by the purchasing continuation; the
    // closure migration adds columns and therefore must run after that script.
    _ when fileName.Equals("purchasing-forward-fix-final-continuation.sql", StringComparison.Ordinal) => 10,
    // Requisition tables must exist before the audit-history migration and before
    // the remaining Purchasing continuation fixes during a fresh bootstrap.
    _ when fileName.Equals("purchasing-forward-fix-budget-control-bc01-requisition.sql", StringComparison.Ordinal) => 9,
    _ when fileName.Equals("purchasing-forward-fix-bc01-requisition-history.sql", StringComparison.Ordinal) => 10,
    // These requisition contract extensions alter the conversion table created by
    // the budget-control foundation, so they must follow it during fresh bootstrap.
    _ when fileName.Equals("purchasing-forward-fix-requisition-command-idempotency.sql", StringComparison.Ordinal) => 10,
    _ when fileName.Equals("purchasing-forward-fix-requisition-financial-scope.sql", StringComparison.Ordinal) => 11,
    _ when fileName.Equals("purchasing-forward-fix-closure.sql", StringComparison.Ordinal) => 11,
    _ when fileName.Equals("purchasing-forward-fix-runtime-permissions.sql", StringComparison.Ordinal) => 12,
    _ when fileName.Equals("purchasing-forward-fix-z-legacy-approval-recovery.sql", StringComparison.Ordinal) => 12,
    _ when fileName.Equals("purchasing-forward-fix-quality-return-idempotency.sql", StringComparison.Ordinal) => 13,
    _ when fileName.Equals("purchasing-forward-fix-receipt-payload-hash.sql", StringComparison.Ordinal) => 14,
    _ when fileName.Equals("inventory-forward-fix-transfer-receipt-request-hash.sql", StringComparison.Ordinal) => 15,
    _ when fileName.Equals("inventory-forward-fix-opening-stock-batches.sql", StringComparison.Ordinal) => 16,
    _ when fileName.Equals("inventory-forward-fix-opening-legacy-reference.sql", StringComparison.Ordinal) => 18,
    _ when fileName.Equals("purchasing-forward-fix-over-receipt-policy.sql", StringComparison.Ordinal) => 16,
    _ when fileName.Equals("purchasing-forward-fix-over-receipt-policy-compat.sql", StringComparison.Ordinal) => 17,
    _ when fileName.Equals("purchasing-forward-fix-document-number.sql", StringComparison.Ordinal) => 19,
    // Calculation evidence adds columns to the statutory settings table; keep the
    // settings table migration ahead of it for fresh database bootstrap.
    _ when fileName.Equals("payroll-forward-fix-statutory-settings.sql", StringComparison.Ordinal) => 4,
    _ when fileName.Equals("payroll-forward-fix-opening-balance-loan-schedule.sql", StringComparison.Ordinal) => 6,
    _ when fileName.Equals("payroll-forward-fix-supplemental-input-target.sql", StringComparison.Ordinal) => 7,
    // The advance table is created by the Expenses workflow foundation; due-date
    // columns must be added only after that table exists on a fresh bootstrap.
    _ when fileName.Equals("expenses-forward-fix-build-now-workflows.sql", StringComparison.Ordinal) => 4,
    _ when fileName.Equals("expenses-forward-fix-advance-due-dates.sql", StringComparison.Ordinal) => 6,
    _ when fileName.Equals("expenses-forward-fix-financial-snapshots.sql", StringComparison.Ordinal) => 7,
    _ when fileName.Equals("expenses-forward-fix-tax-snapshots.sql", StringComparison.Ordinal) => 8,
    _ when fileName.Equals("expenses-forward-fix-advance-fx.sql", StringComparison.Ordinal) => 9,
    _ when fileName.Equals("expenses-forward-fix-card-provider-states.sql", StringComparison.Ordinal) => 10,
    _ when fileName.Equals("expenses-forward-fix-advance-writeoff.sql", StringComparison.Ordinal) => 11,
    _ when fileName.Equals("expenses-forward-fix-published-config-immutability.sql", StringComparison.Ordinal) => 12,
    _ when fileName.Equals("expenses-forward-fix-policy-retirement.sql", StringComparison.Ordinal) => 13,
    _ when fileName.Equals("expenses-forward-fix-daily-lines-and-draft-grants.sql", StringComparison.Ordinal) => 14,
    _ when fileName.Equals("expenses-forward-fix-runtime-audit-privileges.sql", StringComparison.Ordinal) => 15,
    _ when fileName.Equals("expenses-forward-fix-typed-travel-facts.sql", StringComparison.Ordinal) => 16,
    _ when fileName.Equals("expenses-forward-fix-runtime-grants.sql", StringComparison.Ordinal) => 17,
    _ when fileName.Equals("expenses-forward-fix-runtime-report-grants.sql", StringComparison.Ordinal) => 18,
    _ when fileName.Equals("expenses-forward-fix-deletion-attribution.sql", StringComparison.Ordinal) => 19,
    _ when fileName.Equals("expenses-forward-fix-budget-reversal-runtime-privilege.sql", StringComparison.Ordinal) => 20,
    // The exchange table is introduced by this forward-fix and must exist before
    // its grants and seeded permission rows are applied on a fresh database.
    _ when fileName.Equals("pos-forward-fix-exchanges.sql", StringComparison.Ordinal) => 4,
    _ when fileName.Equals("pos-forward-fix-exchanges-permissions.sql", StringComparison.Ordinal) => 5,
    _ when fileName.Equals("pos-forward-fix-exchanges-role-permissions.sql", StringComparison.Ordinal) => 6,
    // The constraint cleanup must run after the project-source fix has created
    // the replacement constraint on a fresh database.
    _ when fileName.Equals("invoicing-forward-fix-project-source-constraint.sql", StringComparison.Ordinal) => 6,
    // The scheduled worker grants reference the function created by this script.
    // Keep its definition ahead of the capability and permission forward-fixes on
    // a fresh bootstrap, while the migration identity remains forward-only.
    _ when fileName.Equals("service-forward-fix-scheduled-worker.sql", StringComparison.Ordinal) => 4,
    // Banking workflow projections are the base tables extended by the later
    // transfer, settlement, and FX evidence fixes. Keep the foundation first
    // during a fresh bootstrap as well as on an upgrade.
    _ when fileName.Equals("banking-forward-fix-workflow-foundations.sql", StringComparison.Ordinal) => 4,
    // Communication inbound media, template language, and worker scripts alter
    // tables introduced in platform-kernel-forward-fix-communication.sql (priority 5),
    // whose name sorts later alphabetically ('-' < '.'). Support operational-foundations
    // and sla-routing create base tables depended on by classification, identity-history,
    // knowledge-versions, handoff-execution, and sla-monitor during a fresh bootstrap.
    _ when fileName.StartsWith("platform-kernel-forward-fix-communication-", StringComparison.Ordinal) => 6,
    _ when fileName.Equals("support-forward-fix-operational-foundations.sql", StringComparison.Ordinal) => 4,
    _ when fileName.Equals("support-forward-fix-sla-routing.sql", StringComparison.Ordinal) => 4,
    _ when fileName.Equals("support-forward-fix-handoff-execution.sql", StringComparison.Ordinal) => 6,
    _ when fileName.Equals("support-forward-fix-sla-monitor.sql", StringComparison.Ordinal) => 6,
    // The dispatcher grants depend on the SLA monitor function and its tables.
    _ when fileName.Equals("support-forward-fix-z-sla-monitor-dispatcher-permissions.sql", StringComparison.Ordinal) => 7,
    _ => 5
};

sealed record ModuleManifest(string Id, IReadOnlyList<string> HardDependencies);
