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
$repositoryRoot = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../..'))
. (Join-Path $PSScriptRoot 'local-postgres-acceptance-safety.ps1')
if ($UseExistingDevelopment) {
    $existingConnection = $env:TODIR_DATABASE_CONNECTION
    if ([string]::IsNullOrWhiteSpace($existingConnection)) { throw 'Set TODIR_DATABASE_CONNECTION to the existing local Development database.' }
    if ($env:DOTNET_ENVIRONMENT -notmatch '^(?i:Development)$' -and $env:ASPNETCORE_ENVIRONMENT -notmatch '^(?i:Development)$') { throw 'Existing-database mode requires an explicit Development environment.' }
    if ($env:DOTNET_ENVIRONMENT -match '^(?i:Production)$' -or $env:ASPNETCORE_ENVIRONMENT -match '^(?i:Production)$') { throw 'The existing-database acceptance mode is disabled in Production.' }
    function ConvertFrom-ConnectionString([string]$Connection) {
        $parts = @{}
        foreach ($part in ($Connection -split ';')) {
            if ($part -match '^\s*(?<key>[^=]+)\s*=\s*(?<value>.*)\s*$') { $parts[$matches.key.Trim().ToLowerInvariant()] = $matches.value.Trim() }
        }
        return $parts
    }
    $existingParts = ConvertFrom-ConnectionString $existingConnection
    $canonicalConfig = Get-Content -Raw -LiteralPath (Join-Path $repositoryRoot 'backend/appsettings.Development.json') | ConvertFrom-Json
    $canonicalParts = ConvertFrom-ConnectionString ([string]$canonicalConfig.ConnectionStrings.Todir)
    $existingHost = $existingParts['host']; if ([string]::IsNullOrWhiteSpace($existingHost)) { $existingHost = $existingParts['server'] }
    $canonicalHost = $canonicalParts['host']; if ([string]::IsNullOrWhiteSpace($canonicalHost)) { $canonicalHost = $canonicalParts['server'] }
    $existingDatabase = $existingParts['database']; if ([string]::IsNullOrWhiteSpace($existingDatabase)) { $existingDatabase = $existingParts['initial catalog'] }
    $canonicalDatabase = $canonicalParts['database']; if ([string]::IsNullOrWhiteSpace($canonicalDatabase)) { $canonicalDatabase = $canonicalParts['initial catalog'] }
    $existingPort = $existingParts['port']; if ([string]::IsNullOrWhiteSpace($existingPort)) { $existingPort = '5432' }
    $canonicalPort = $canonicalParts['port']; if ([string]::IsNullOrWhiteSpace($canonicalPort)) { $canonicalPort = '5432' }
    $existingUser = $existingParts['username']; if ([string]::IsNullOrWhiteSpace($existingUser)) { $existingUser = $existingParts['user id'] }
    $canonicalUser = $canonicalParts['username']; if ([string]::IsNullOrWhiteSpace($canonicalUser)) { $canonicalUser = $canonicalParts['user id'] }
    if ([string]::IsNullOrWhiteSpace($canonicalDatabase) -or [string]::IsNullOrWhiteSpace($canonicalHost) -or [string]::IsNullOrWhiteSpace($canonicalUser)) { throw 'Canonical Development database configuration is missing; refusing existing-database acceptance.' }
    if ($existingHost -notin @('localhost', '127.0.0.1', '::1') -or
        -not [string]::Equals($existingHost, $canonicalHost, [StringComparison]::OrdinalIgnoreCase) -or
        $existingPort -ne $canonicalPort -or
        -not [string]::Equals($existingUser, $canonicalUser, [StringComparison]::OrdinalIgnoreCase) -or
        -not [string]::Equals($existingDatabase, $canonicalDatabase, [StringComparison]::OrdinalIgnoreCase)) {
        throw 'Existing-database mode accepts only the canonical local Development host, port, database, and runtime role.'
    }
    if ($existingDatabase.ToLowerInvariant() -in @('postgres', 'template0', 'template1')) { throw 'System databases are forbidden for acceptance.' }
    $global:LASTEXITCODE = 0
    & $Acceptance
    if ($LASTEXITCODE -ne 0) { throw "Acceptance command failed (exit $LASTEXITCODE)." }
    Write-Output "Acceptance command completed against configured local Development database '$existingDatabase'. No database or container was created."
    return
}
if ([string]::IsNullOrWhiteSpace($TestId)) { throw 'Supply -UseExistingDevelopment for ordinary tests, or an exact -TestId for an isolated disposable acceptance batch.' }
$container = "accept-$TestId"
$database = 'acceptance_' + $TestId.Replace('-', '_')
$ownedBase = [IO.Path]::GetFullPath((Join-Path ([IO.Path]::GetTempPath()) 'todir-erp-acceptance'))
$storage = [IO.Path]::GetFullPath((Join-Path $ownedBase $TestId))
$ownerMarker = Join-Path $storage '.acceptance-owner'
$environmentKeys = @('TODIR_MIGRATOR_CONNECTION', 'TODIR_DATABASE_CONNECTION', 'TODIR_P04_ADMIN_CONNECTION', 'TODIR_P04_RUNTIME_CONNECTION', 'TODIR_ACCEPTANCE_DISPOSABLE', 'TODIR_ACCEPTANCE_CONTAINER', 'TODIR_ACCEPTANCE_TEST_CONTAINER', 'TODIR_ACCEPTANCE_DATABASE', 'TODIR_INVENTORY_OWNER_TEST_CONNECTION', 'TODIR_INVENTORY_TEST_CONNECTION', 'TODIR_INVENTORY_REBUILD_ADMIN_CONNECTION', 'TODIR_INVENTORY_REBUILD_TEST_ID', 'TODIR_LEDGER_TEST_CONNECTION', 'TODIR_LEDGER_WORKER_CONNECTION', 'TODIR_RUNTIME_PASSWORD', 'TODIR_HR_TEST_DATABASE', 'DOTNET_ENVIRONMENT', 'SEED_DEFAULT_PASSWORD')
$previousEnvironment = @{}
foreach ($key in $environmentKeys) { $previousEnvironment[$key] = [Environment]::GetEnvironmentVariable($key, 'Process') }
$failure = $null
$cleanupErrors = [Collections.Generic.List[string]]::new()
$containerCreated = $false
$mutexHash = [Convert]::ToHexString([Security.Cryptography.SHA256]::HashData([Text.Encoding]::UTF8.GetBytes($TestId)))
$testMutex = [Threading.Mutex]::new($false, "Global\TodirAcceptance-$mutexHash")
try { if (-not $testMutex.WaitOne(0)) { $testMutex.Dispose(); throw "Acceptance test ID is already in use: $TestId" } }
catch [Threading.AbandonedMutexException] { }

function Invoke-DockerChecked([string[]]$Arguments) {
    $result = @(& docker @Arguments 2>&1)
    if ($LASTEXITCODE -ne 0) { throw "Docker operation failed (exit $LASTEXITCODE): $($Arguments[0])." }
    return $result
}

function Assert-OwnedStorage {
    Assert-NoReparsePointInPath $ownedBase
    Assert-NoReparsePointInPath $storage
    $prefix = $ownedBase.TrimEnd([IO.Path]::DirectorySeparatorChar) + [IO.Path]::DirectorySeparatorChar
    if (-not $storage.StartsWith($prefix, [StringComparison]::OrdinalIgnoreCase) -or $storage -eq $ownedBase) { throw 'Disposable storage escaped its owned temporary root.' }
    if (Test-Path -LiteralPath $storage) {
        Assert-NoReparsePointInPath $ownerMarker
        if (-not (Test-Path -LiteralPath $ownerMarker -PathType Leaf) -or (Get-Content -Raw -LiteralPath $ownerMarker) -ne $TestId) {
            throw "Existing disposable storage lacks the exact test-ID ownership marker: $storage"
        }
    }
}

function Get-OwnedContainer {
    $output = @(& docker inspect $container --format '{{json .}}' 2>&1)
    if ($LASTEXITCODE -ne 0) {
        $message = $output -join ' '
        if ($message -match '(?i)no such (object|container)') { return $null }
        throw "Cannot prove acceptance container absence: $message"
    }
    if (-not $output) { throw 'Docker returned no inspection data for the acceptance container.' }
    try { return ($output -join "`n") | ConvertFrom-Json } catch { throw 'Docker returned invalid inspection data for the acceptance container.' }
}

function Test-ExpectedBindSource([string]$Actual, [string]$Expected) {
    $expectedFull = [IO.Path]::GetFullPath($Expected).Replace('\','/').TrimEnd('/').ToLowerInvariant()
    $actualNormalized = $Actual.Replace('\','/').TrimEnd('/').ToLowerInvariant()
    $candidates = @($expectedFull)
    if ($expectedFull -match '^([a-z]):/(.*)$') {
        $drive = $matches[1]; $relative = $matches[2]
        $candidates += "/run/desktop/mnt/host/$drive/$relative", "/host_mnt/$drive/$relative"
    }
    return $actualNormalized -in $candidates
}

function Test-ContainerAbsentByName([string]$Name) {
    $output = @(& docker inspect $Name --format '{{json .}}' 2>&1)
    if ($LASTEXITCODE -eq 0) { return $false }
    if (($output -join ' ') -match '(?i)no such (object|container)') { return $true }
    throw "Cannot prove acceptance container absence for '$Name': $($output -join ' ')"
}

function Assert-AnonymousAcceptanceVolume([string]$VolumeName, [string]$ContainerName) {
    if ($VolumeName -notmatch '^[a-f0-9]{64}$') { throw "Refusing a non-anonymous acceptance volume: $VolumeName" }
    $volumeOutput = @(Invoke-DockerChecked @('volume','inspect',$VolumeName,'--format','{{json .}}'))
    $volume = ($volumeOutput -join "`n") | ConvertFrom-Json
    if ($volume.Name -ne $VolumeName -or $volume.Driver -ne 'local' -or $volume.Scope -ne 'local' -or
        ($null -ne $volume.Labels -and @($volume.Labels.PSObject.Properties).Count -gt 0)) {
        throw "Refusing an acceptance volume without exact anonymous local-volume identity: $VolumeName"
    }
    $users = @(Invoke-DockerChecked @('ps','-a','--filter',"volume=$VolumeName",'--format','{{.Names}}'))
    if ($users.Count -ne 1 -or $users[0].Trim() -ne $ContainerName) {
        throw "Refusing an anonymous volume attached outside its exact acceptance container: $VolumeName"
    }
}

function Remove-VerifiedAnonymousVolume([string]$VolumeName, [string]$ContainerName) {
    if ($VolumeName -notmatch '^[a-f0-9]{64}$') { throw "Refusing to remove a non-anonymous acceptance volume: $VolumeName" }
    $volumeOutput = @(& docker volume inspect $VolumeName --format '{{json .}}' 2>&1)
    if ($LASTEXITCODE -ne 0) {
        if (($volumeOutput -join ' ') -match '(?i)no such (object|volume)') { return }
        throw "Cannot prove acceptance volume absence or identity: $($volumeOutput -join ' ')"
    }
    $volume = ($volumeOutput -join "`n") | ConvertFrom-Json
    if ($volume.Name -ne $VolumeName -or $volume.Driver -ne 'local' -or $volume.Scope -ne 'local' -or
        ($null -ne $volume.Labels -and @($volume.Labels.PSObject.Properties).Count -gt 0)) {
        throw "Refusing to remove an acceptance volume without exact anonymous local-volume identity: $VolumeName"
    }
    # `docker rm` with an auto-remove container may already remove this volume.
    $afterOutput = @(& docker volume inspect $VolumeName --format '{{json .}}' 2>&1)
    if ($LASTEXITCODE -ne 0) {
        if (($afterOutput -join ' ') -match '(?i)no such (object|volume)') { return }
        throw "Cannot prove anonymous acceptance volume absence: $($afterOutput -join ' ')"
    }
    $remainingVolume = ($afterOutput -join "`n") | ConvertFrom-Json
    if ($remainingVolume.Name -ne $VolumeName -or $remainingVolume.Driver -ne 'local' -or $remainingVolume.Scope -ne 'local' -or
        ($null -ne $remainingVolume.Labels -and @($remainingVolume.Labels.PSObject.Properties).Count -gt 0)) {
        throw "Refusing to delete an anonymous volume whose identity changed: $VolumeName"
    }
    $remainingUsers = @(Invoke-DockerChecked @('ps','-a','--filter',"volume=$VolumeName",'--format','{{.Names}}'))
    if ($remainingUsers.Count -ne 0) { throw "Anonymous acceptance volume is still attached after its owned container was removed: $VolumeName" }
    Invoke-DockerChecked @('volume','rm',$VolumeName) | Out-Null
    $removedOutput = @(& docker volume inspect $VolumeName --format '{{json .}}' 2>&1)
    if ($LASTEXITCODE -eq 0) { throw "Anonymous acceptance volume remains after cleanup: $VolumeName" }
    if (($removedOutput -join ' ') -notmatch '(?i)no such (object|volume)') {
        throw "Cannot prove anonymous acceptance volume removal: $($removedOutput -join ' ')"
    }
}

function Remove-OwnedContainer([bool]$AllowRunning) {
    $details = Get-OwnedContainer
    if ($null -eq $details) { return }
    if ($details.Name -ne "/$container" -or $details.Config.Labels.'todir.acceptance.test' -ne $TestId -or $details.Config.Labels.'todir.acceptance.disposable' -ne 'true') {
        throw "Refusing to remove a container without matching acceptance ownership: $container"
    }
    if ($details.State.Running -and -not $AllowRunning) { throw "Refusing to reuse an active acceptance container for test ID $TestId." }
    $mounts = @($details.Mounts)
    $bindMounts = @($mounts | Where-Object { $_.Type -eq 'bind' })
    $volumeMounts = @($mounts | Where-Object { $_.Type -eq 'volume' })
    $legacyVolume = $bindMounts.Count -eq 0 -and $mounts.Count -eq 1 -and $volumeMounts.Count -eq 1 -and $volumeMounts[0].Destination -eq '/var/lib/postgresql'
    $ownedBind = $bindMounts.Count -eq 1 -and $bindMounts[0].Destination -eq '/var/lib/postgresql' -and
        (Test-ExpectedBindSource ([string]$bindMounts[0].Source) $storage)
    if ((@($mounts | Where-Object { $_.Type -notin @('bind','volume') }).Count -ne 0) -or
        (-not $legacyVolume -and -not $ownedBind)) {
        throw "Refusing cleanup because the acceptance container mounts do not exactly match its test-owned bind storage: $container"
    }
    if ($ownedBind) {
        Assert-OwnedStorage
    }
    $volumeNames = @($volumeMounts | ForEach-Object { [string]$_.Name } | Sort-Object -Unique)
    foreach ($volumeName in $volumeNames) { Assert-AnonymousAcceptanceVolume $volumeName $container }
    Invoke-DockerChecked @('rm', '-f', $container) | Out-Null
    if (-not (Test-ContainerAbsentByName $container)) { throw "Acceptance container remains after cleanup: $container" }
    foreach ($volumeName in $volumeNames) { Remove-VerifiedAnonymousVolume $volumeName $container }
}

function Remove-LegacyNamedContainer([string]$Name) {
    $output = @(& docker inspect $Name --format '{{json .}}' 2>&1)
    if ($LASTEXITCODE -ne 0) {
        if (($output -join ' ') -match '(?i)no such (object|container)') { return }
        throw "Cannot prove legacy acceptance container absence: $($output -join ' ')"
    }
    $details = ($output -join "`n") | ConvertFrom-Json
    if ($details.Name -ne "/$Name" -or $details.State.Running) {
        throw "Refusing to clean an active or unexpected legacy acceptance container: $Name"
    }
    if ([string]$details.Config.Image -notmatch '(?i)(^|/)postgres(:|$)') {
        throw "Refusing to clean a legacy test-ID container that is not a PostgreSQL image: $Name"
    }
    $labels = $details.Config.Labels
    $testLabel = if ($null -eq $labels) { $null } else { $labels.PSObject.Properties['todir.acceptance.test'] }
    $disposableLabel = if ($null -eq $labels) { $null } else { $labels.PSObject.Properties['todir.acceptance.disposable'] }
    if ($null -eq $testLabel -or [string]$testLabel.Value -ne $TestId -or
        $null -eq $disposableLabel -or [string]$disposableLabel.Value -ne 'true') {
        throw "Refusing to clean a legacy container without exact test-ID and disposable ownership labels: $Name"
    }
    $mounts = @($details.Mounts)
    if ($mounts.Count -ne 1 -or $mounts[0].Destination -ne '/var/lib/postgresql') {
        throw "Refusing to clean a legacy container with an unexpected mount set: $Name"
    }
    if ($mounts[0].Type -eq 'bind') {
        if (-not (Test-ExpectedBindSource ([string]$mounts[0].Source) $storage)) {
            throw "Refusing to clean a legacy bind mount outside this exact test ID: $Name"
        }
        Assert-OwnedStorage
    } elseif ($mounts[0].Type -eq 'volume') {
        $volumeName = [string]$mounts[0].Name
        Assert-AnonymousAcceptanceVolume $volumeName $Name
    } else { throw "Refusing to clean a legacy container with unsupported mount type: $Name" }
    Invoke-DockerChecked @('rm','-f',$Name) | Out-Null
    if (-not (Test-ContainerAbsentByName $Name)) { throw "Legacy acceptance container remains after cleanup: $Name" }
    if ($mounts[0].Type -eq 'volume') { Remove-VerifiedAnonymousVolume ([string]$mounts[0].Name) $Name }
}

try {
    if (-not (Get-Command docker -ErrorAction SilentlyContinue)) { throw 'Docker is required for local acceptance.' }
    if ($SeedDevelopment -and $SkipMigration) { throw 'Development Seed requires canonical migration.' }
    Assert-OwnedStorage
    $existingContainer = Get-OwnedContainer
    if ($null -ne $existingContainer -and -not (Test-Path -LiteralPath $storage)) {
        $existingMounts = @($existingContainer.Mounts)
        if ($existingMounts.Count -ne 1 -or $existingMounts[0].Type -ne 'volume' -or $existingMounts[0].Destination -ne '/var/lib/postgresql') {
            throw "A matching test container lacks its owned bind storage and is not a verified legacy anonymous-volume run: $TestId"
        }
    }
    # The exact test-ID mutex and labels prove that any existing container is an abandoned run.
    # Remove only that container after verifying its bind mount and ownership marker.
    Remove-OwnedContainer $true
    foreach ($legacyName in @("todir-$TestId", "todir-inventory-acceptance-$TestId") | Select-Object -Unique) {
        if ($legacyName -ne $container) { Remove-LegacyNamedContainer $legacyName }
    }
    if (Test-Path -LiteralPath $storage) { Assert-OwnedStorage; Remove-Item -LiteralPath $storage -Recurse -Force }
    # Creating the exact owned bind path and marker is the storage preflight;
    # PostgreSQL allocation failures are reported and cleaned up in finally.
    New-Item -ItemType Directory -Path $storage -Force | Out-Null
    Set-Content -LiteralPath $ownerMarker -Value $TestId -NoNewline
    Assert-OwnedStorage
    $adminPassword = [Convert]::ToHexString([Security.Cryptography.RandomNumberGenerator]::GetBytes(16))
    $runtimePassword = [Convert]::ToHexString([Security.Cryptography.RandomNumberGenerator]::GetBytes(16))
    $seedPassword = 'A9x' + [Convert]::ToHexString([Security.Cryptography.RandomNumberGenerator]::GetBytes(12))
    Invoke-DockerChecked @('run', '-d', '--rm', '--name', $container,
        '--label', "todir.acceptance.test=$TestId", '--label', 'todir.acceptance.disposable=true',
        '--mount', "type=bind,source=$storage,target=/var/lib/postgresql",
        '-p', '127.0.0.1::5432', '-e', "POSTGRES_PASSWORD=$adminPassword", '-e', "POSTGRES_DB=$database", $PostgresImage) | Out-Null
    $containerCreated = $true
    $details = (Invoke-DockerChecked @('inspect', $container, '--format', '{{json .}}') | Select-Object -First 1) | ConvertFrom-Json
    if (@($details.Mounts | Where-Object { $_.Type -eq 'volume' }).Count -ne 0 -or
        @($details.Mounts | Where-Object { $_.Type -eq 'bind' -and $_.Destination -eq '/var/lib/postgresql' }).Count -ne 1) {
        throw 'Disposable PostgreSQL must have one bind-mounted data directory and no Docker volume.'
    }
    if (@($details.Mounts).Count -ne 1 -or -not (Test-ExpectedBindSource ([string]$details.Mounts[0].Source) $storage)) { throw 'Disposable PostgreSQL data mount does not point to its exact test-owned storage.' }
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
    $env:TODIR_ACCEPTANCE_DISPOSABLE = 'true'
    $env:TODIR_ACCEPTANCE_CONTAINER = $container
    $env:TODIR_ACCEPTANCE_TEST_CONTAINER = $container
    $env:TODIR_ACCEPTANCE_DATABASE = $database
    $env:TODIR_DATABASE_CONNECTION = $runtimeConnection
    $env:TODIR_P04_RUNTIME_CONNECTION = $runtimeConnection
    $env:TODIR_INVENTORY_OWNER_TEST_CONNECTION = $runtimeConnection
    $env:TODIR_INVENTORY_TEST_CONNECTION = $runtimeConnection
    $env:TODIR_LEDGER_TEST_CONNECTION = $runtimeConnection
    $env:TODIR_LEDGER_WORKER_CONNECTION = $runtimeConnection
    $env:TODIR_INVENTORY_REBUILD_ADMIN_CONNECTION = $adminConnection
    $env:TODIR_INVENTORY_REBUILD_TEST_ID = $TestId
    $env:TODIR_RUNTIME_PASSWORD = $runtimePassword
    $env:DOTNET_ENVIRONMENT = 'Development'
    $env:SEED_DEFAULT_PASSWORD = $seedPassword
    if ($SeedDevelopment) { $env:TODIR_HR_TEST_DATABASE = '1' }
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
    try { Remove-OwnedContainer $true } catch { $cleanupErrors.Add($_.Exception.Message) }
    if ($cleanupErrors.Count -eq 0) {
        try {
            if ($null -ne (Get-OwnedContainer)) { throw "Refusing to delete acceptance storage while its container remains: $container" }
            Assert-OwnedStorage
            if (Test-Path -LiteralPath $storage) { Remove-Item -LiteralPath $storage -Recurse -Force; if (Test-Path -LiteralPath $storage) { throw "Acceptance storage remains after cleanup: $storage" } }
        } catch { $cleanupErrors.Add($_.Exception.Message) }
    } else { $cleanupErrors.Add("Preserved test storage because Docker container absence was not proven: $storage") }
    foreach ($key in $environmentKeys) { [Environment]::SetEnvironmentVariable($key, $previousEnvironment[$key], 'Process') }
    try { $testMutex.ReleaseMutex() } catch { }
    $testMutex.Dispose()
}
if ($cleanupErrors.Count -gt 0) { throw "Disposable acceptance cleanup failed: $($cleanupErrors -join '; ')" }
if ($null -ne $failure) { throw $failure }
