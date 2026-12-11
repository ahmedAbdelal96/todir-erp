[CmdletBinding()]
param(
    [Parameter(Mandatory = $false)]
    [ValidatePattern('^[a-z0-9][a-z0-9-]{2,47}$')]
    [string]$TestId,
    [Parameter(Mandatory = $true)]
    [scriptblock]$Acceptance,
    [string]$PostgresImage = 'postgres:18',
    [switch]$UseExistingDevelopment,
    [switch]$SeedDevelopment,
    [switch]$SkipMigration
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
if ($UseExistingDevelopment) {
    $existingConnection = $env:TODIR_DATABASE_CONNECTION
    if ([string]::IsNullOrWhiteSpace($existingConnection)) { throw 'Set TODIR_DATABASE_CONNECTION to the existing local Development database.' }
    if ($env:DOTNET_ENVIRONMENT -eq 'Production' -or $env:ASPNETCORE_ENVIRONMENT -eq 'Production') { throw 'The existing-database acceptance mode is disabled in Production.' }
    $existingParts = @{}
    foreach ($part in ($existingConnection -split ';')) {
        if ($part -match '^\s*(?<key>[^=]+)\s*=\s*(?<value>.*)\s*$') { $existingParts[$matches.key.Trim().ToLowerInvariant()] = $matches.value.Trim() }
    }
    $existingHost = $existingParts['host']
    if ([string]::IsNullOrWhiteSpace($existingHost)) { $existingHost = $existingParts['server'] }
    $existingDatabase = $existingParts['database']
    if ([string]::IsNullOrWhiteSpace($existingDatabase)) { $existingDatabase = $existingParts['initial catalog'] }
    if ($existingHost -notin @('localhost', '127.0.0.1', '::1')) { throw 'Existing-database mode accepts only the local project Development database.' }
    if ([string]::IsNullOrWhiteSpace($existingDatabase)) { throw 'The existing Development database name is required.' }
    $global:LASTEXITCODE = 0
    & $Acceptance
    if ($LASTEXITCODE -ne 0) { throw "Acceptance command failed (exit $LASTEXITCODE)." }
    Write-Output "Acceptance command completed against configured local Development database '$existingDatabase'. No database or container was created."
    return
}
if ([string]::IsNullOrWhiteSpace($TestId)) { throw 'Supply -UseExistingDevelopment for ordinary tests, or an exact -TestId for an isolated disposable acceptance batch.' }
$container = "accept-$TestId"
$database = 'acceptance_' + $TestId.Replace('-', '_')
$repositoryRoot = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../..'))
$ownedBase = [IO.Path]::GetFullPath((Join-Path ([IO.Path]::GetTempPath()) 'todir-erp-acceptance'))
$storage = [IO.Path]::GetFullPath((Join-Path $ownedBase $TestId))
$ownerMarker = Join-Path $storage '.acceptance-owner'
$environmentKeys = @('TODIR_MIGRATOR_CONNECTION', 'TODIR_DATABASE_CONNECTION', 'TODIR_P04_ADMIN_CONNECTION', 'TODIR_P04_RUNTIME_CONNECTION', 'TODIR_INVENTORY_OWNER_TEST_CONNECTION', 'TODIR_INVENTORY_TEST_CONNECTION', 'TODIR_RUNTIME_PASSWORD', 'DOTNET_ENVIRONMENT', 'SEED_DEFAULT_PASSWORD')
$previousEnvironment = @{}
foreach ($key in $environmentKeys) { $previousEnvironment[$key] = [Environment]::GetEnvironmentVariable($key, 'Process') }
$failure = $null
$cleanupErrors = [Collections.Generic.List[string]]::new()

function Invoke-DockerChecked([string[]]$Arguments) {
    $result = @(& docker @Arguments 2>&1)
    if ($LASTEXITCODE -ne 0) { throw "Docker operation failed (exit $LASTEXITCODE): $($Arguments[0])." }
    return $result
}

function Assert-FreeDisk {
    $systemRoot = [IO.Path]::GetPathRoot([Environment]::SystemDirectory)
    $storageRoot = [IO.Path]::GetPathRoot($ownedBase)
    $roots = @($storageRoot, $systemRoot) | Select-Object -Unique
    foreach ($root in $roots) {
        $free = ([IO.DriveInfo]::new($root)).AvailableFreeSpace
        if ($free -lt 10GB) { throw "Acceptance requires at least 10 GB free on $root; available $([math]::Round($free / 1GB, 2)) GB." }
    }
}

function Assert-OwnedStorage {
    $prefix = $ownedBase.TrimEnd([IO.Path]::DirectorySeparatorChar) + [IO.Path]::DirectorySeparatorChar
    if (-not $storage.StartsWith($prefix, [StringComparison]::OrdinalIgnoreCase) -or $storage -eq $ownedBase) { throw 'Disposable storage escaped its owned temporary root.' }
    if (Test-Path -LiteralPath $storage) {
        if (-not (Test-Path -LiteralPath $ownerMarker -PathType Leaf) -or (Get-Content -Raw -LiteralPath $ownerMarker) -ne $TestId) {
            throw "Existing disposable storage lacks the exact test-ID ownership marker: $storage"
        }
    }
}

function Remove-OwnedContainer {
    $json = & docker inspect $container --format '{{json .}}' 2>$null
    if ($LASTEXITCODE -ne 0 -or -not $json) { return }
    $details = $json | ConvertFrom-Json
    if ($details.Config.Labels.'todir.acceptance.test' -ne $TestId -or $details.Config.Labels.'todir.acceptance.disposable' -ne 'true') {
        throw "Refusing to remove a container without matching acceptance ownership: $container"
    }
    $anonymous = @($details.Mounts | Where-Object { $_.Type -eq 'volume' })
    foreach ($mount in $anonymous) {
        if ($mount.Name -notmatch '^[a-f0-9]{64}$' -or $mount.Destination -ne '/var/lib/postgresql') {
            throw "Refusing to remove an unrecognized volume from $container"
        }
    }
    Invoke-DockerChecked @('rm', '-f', $container) | Out-Null
    foreach ($mount in $anonymous) {
        $otherUsers = @(Invoke-DockerChecked @('ps', '-a', '--filter', "volume=$($mount.Name)", '--format', '{{.Names}}'))
        if ($otherUsers.Count -ne 0) { throw "Temporary volume remains attached to another container: $($mount.Name)" }
        Invoke-DockerChecked @('volume', 'rm', $mount.Name) | Out-Null
    }
}

try {
    if (-not (Get-Command docker -ErrorAction SilentlyContinue)) { throw 'Docker is required for local acceptance.' }
    if ($SeedDevelopment -and $SkipMigration) { throw 'Development Seed requires canonical migration.' }
    Assert-OwnedStorage
    Remove-OwnedContainer
    if (Test-Path -LiteralPath $storage) { Remove-Item -LiteralPath $storage -Recurse -Force }
    Assert-FreeDisk
    New-Item -ItemType Directory -Path $storage -Force | Out-Null
    Set-Content -LiteralPath $ownerMarker -Value $TestId -NoNewline
    $adminPassword = [Convert]::ToHexString([Security.Cryptography.RandomNumberGenerator]::GetBytes(16))
    $runtimePassword = [Convert]::ToHexString([Security.Cryptography.RandomNumberGenerator]::GetBytes(16))
    $seedPassword = 'A9x' + [Convert]::ToHexString([Security.Cryptography.RandomNumberGenerator]::GetBytes(12))
    Invoke-DockerChecked @('run', '-d', '--rm', '--name', $container,
        '--label', "todir.acceptance.test=$TestId", '--label', 'todir.acceptance.disposable=true',
        '--mount', "type=bind,source=$storage,target=/var/lib/postgresql",
        '-p', '127.0.0.1::5432', '-e', "POSTGRES_PASSWORD=$adminPassword", '-e', "POSTGRES_DB=$database", $PostgresImage) | Out-Null
    $details = (Invoke-DockerChecked @('inspect', $container, '--format', '{{json .}}') | Select-Object -First 1) | ConvertFrom-Json
    if (@($details.Mounts | Where-Object { $_.Type -eq 'volume' }).Count -ne 0 -or
        @($details.Mounts | Where-Object { $_.Type -eq 'bind' -and $_.Destination -eq '/var/lib/postgresql' }).Count -ne 1) {
        throw 'Disposable PostgreSQL must have one bind-mounted data directory and no Docker volume.'
    }
    $port = [int]$details.NetworkSettings.Ports.'5432/tcp'[0].HostPort
    $consecutiveReady = 0
    for ($attempt = 0; $attempt -lt 180; $attempt++) {
        & docker exec $container pg_isready -U postgres -d $database *> $null
        if ($LASTEXITCODE -eq 0) {
            $probe = & docker exec -e "PGPASSWORD=$adminPassword" $container psql -h 127.0.0.1 -U postgres -d $database -Atqc 'select 1' 2>$null
            if ($LASTEXITCODE -eq 0 -and ($probe -join '').Trim() -eq '1') { $consecutiveReady++ } else { $consecutiveReady = 0 }
        }
        if ($consecutiveReady -ge 2) { break }
        Start-Sleep -Milliseconds 500
    }
    if ($consecutiveReady -lt 2) {
        $recentLog = @(& docker logs --tail 20 $container 2>&1)
        throw "Disposable PostgreSQL did not become ready. Recent container log: $($recentLog -join ' | ')"
    }

    $adminConnection = "Host=127.0.0.1;Port=$port;Database=$database;Username=postgres;Password=$adminPassword"
    $runtimeConnection = "Host=127.0.0.1;Port=$port;Database=$database;Username=erp_app;Password=$runtimePassword"
    $env:TODIR_MIGRATOR_CONNECTION = $adminConnection
    $env:TODIR_P04_ADMIN_CONNECTION = $adminConnection
    $env:TODIR_DATABASE_CONNECTION = $runtimeConnection
    $env:TODIR_P04_RUNTIME_CONNECTION = $runtimeConnection
    $env:TODIR_INVENTORY_OWNER_TEST_CONNECTION = $runtimeConnection
    $env:TODIR_INVENTORY_TEST_CONNECTION = $runtimeConnection
    $env:TODIR_RUNTIME_PASSWORD = $runtimePassword
    $env:DOTNET_ENVIRONMENT = 'Development'
    $env:SEED_DEFAULT_PASSWORD = $seedPassword
    if (-not $SkipMigration) {
        $migrationArgs = if ($SeedDevelopment) { @('--seed', 'development') } else { @('--no-seed') }
        & dotnet run --project (Join-Path $repositoryRoot 'backend/DbMigrator/DbMigrator.csproj') -c Release -- @migrationArgs
        if ($LASTEXITCODE -ne 0) { throw "Canonical migration/seed failed (exit $LASTEXITCODE)." }
        $role = @(Invoke-DockerChecked @('exec', '-e', "PGPASSWORD=$runtimePassword", $container,
            'psql', '-h', '127.0.0.1', '-U', 'erp_app', '-d', $database, '-Atqc', 'select current_user'))
        if (($role -join '').Trim() -ne 'erp_app') { throw 'Runtime-role SQL authentication failed.' }
    }
    $global:LASTEXITCODE = 0
    & $Acceptance
    if ($LASTEXITCODE -ne 0) { throw "Acceptance command failed (exit $LASTEXITCODE)." }
    Write-Output "Acceptance command completed on disposable database $database."
}
catch { $failure = $_ }
finally {
    try { Remove-OwnedContainer } catch { $cleanupErrors.Add($_.Exception.Message) }
    try {
        Assert-OwnedStorage
        if (Test-Path -LiteralPath $storage) { Remove-Item -LiteralPath $storage -Recurse -Force }
    } catch { $cleanupErrors.Add($_.Exception.Message) }
    foreach ($key in $environmentKeys) { [Environment]::SetEnvironmentVariable($key, $previousEnvironment[$key], 'Process') }
}
if ($cleanupErrors.Count -gt 0) { throw "Disposable acceptance cleanup failed: $($cleanupErrors -join '; ')" }
if ($null -ne $failure) { throw $failure }
