[CmdletBinding()]
param(
    [string]$EvidenceRoot = (Join-Path (Get-Location) ("artifacts/recovery-" + [Guid]::NewGuid().ToString('N'))),
    [string]$PostgresImage = "postgres:18",
    [switch]$SkipApplicationMigration,
    [ValidatePattern('^recovery-[a-f0-9]{32}$')]
    [string]$TestId = ("recovery-" + [Guid]::NewGuid().ToString('N'))
)

Set-StrictMode -Version Latest
$ErrorActionPreference = "Stop"
. (Join-Path $PSScriptRoot "local-postgres-acceptance-safety.ps1")
$scriptRoot = Split-Path -Parent $PSCommandPath
$repositoryRoot = (Resolve-Path (Join-Path $scriptRoot "../../..")).Path
$evidence = [IO.Path]::GetFullPath($EvidenceRoot)
Assert-NoReparsePointInPath $evidence
$allowedEvidencePrefix = [IO.Path]::GetFullPath((Join-Path $repositoryRoot "artifacts"))
if ($evidence -eq $allowedEvidencePrefix -or -not $evidence.StartsWith($allowedEvidencePrefix + [IO.Path]::DirectorySeparatorChar, [StringComparison]::OrdinalIgnoreCase)) { throw "EvidenceRoot must be a child of the ignored repository artifacts directory." }
if (Test-Path -LiteralPath $evidence) { throw "EvidenceRoot already exists; refusing to reuse recovery evidence or resources." }
$ownership = Join-Path $evidence ".recovery-owner"
$testId = $TestId
$storageRoot = Join-Path ([IO.Path]::GetTempPath()) $testId
Assert-NoReparsePointInPath $storageRoot
$storageOwnership = Join-Path $storageRoot ".todir-recovery-storage-owner"
$testStarted = [DateTimeOffset]::UtcNow
$names = [Collections.Generic.List[string]]::new()
$origin = "todir-$testId-origin"; $target = "todir-$testId-target"; $latestTarget = "todir-$testId-latest"; $brokenTarget = "todir-$testId-broken"; $corruptTarget = "todir-$testId-corrupt"
foreach ($name in @($origin, $target, $latestTarget, $brokenTarget, $corruptTarget)) { $names.Add([string]$name) }
$originData = Join-Path $storageRoot "origin-data"; $baseData = Join-Path $storageRoot "base-backup"; $targetData = Join-Path $storageRoot "target-data"; $latestData = Join-Path $storageRoot "latest-data"; $brokenData = Join-Path $storageRoot "broken-data"; $corruptData = Join-Path $storageRoot "corrupt-data"
$archive = Join-Path $storageRoot "wal"; $brokenArchive = Join-Path $storageRoot "broken-wal"; $corruptArchive = Join-Path $storageRoot "corrupt-wal"; $backupRepository = Join-Path $storageRoot "logical-backups"
$port = 18000 + (Get-Random -Minimum 100 -Maximum 700); $targetPort = $port + 1; $latestPort = $port + 2; $brokenPort = $port + 3; $corruptPort = $port + 4; $apiPort = $port + 5
$targetMarker = "pitr-target-$($testId.Substring($testId.Length - 12))"
$tenantA = "11111111-1111-1111-1111-111111111111"; $tenantB = "22222222-2222-2222-2222-222222222222"
$keyBytes = [byte[]]::new(32); [Security.Cryptography.RandomNumberGenerator]::Fill($keyBytes); $key = [Convert]::ToBase64String($keyBytes)
$wrongKeyBytes = [byte[]]::new(32); [Security.Cryptography.RandomNumberGenerator]::Fill($wrongKeyBytes); $wrongKey = [Convert]::ToBase64String($wrongKeyBytes)
$previousBackupKey = $env:TODIR_BACKUP_ENCRYPTION_KEY
$mutexHash = [Convert]::ToHexString([Security.Cryptography.SHA256]::HashData([Text.Encoding]::UTF8.GetBytes($testId)))
$testMutex = [Threading.Mutex]::new($false, "Global\TodirAcceptance-$mutexHash")
try { if (-not $testMutex.WaitOne(0)) { $testMutex.Dispose(); throw "Recovery test ID is already in use: $testId" } }
catch [Threading.AbandonedMutexException] { }
$results = [ordered]@{ testId = $testId; commit = ((git -C $repositoryRoot rev-parse HEAD).Trim()); postgresImage = $PostgresImage; postgresVersion = $null; backupId = $null; recoveryTarget = $null; status = "failed"; checks = [ordered]@{}; environment = [ordered]@{ origin = $origin; target = $target; evidenceRoot = $evidence } }
$failure = $null

function Invoke-DockerChecked {
    param([Parameter(Mandatory = $true)][string[]]$Arguments)
    $output = & docker @Arguments 2>&1
    if ($LASTEXITCODE -ne 0) { throw "Docker command failed (exit $LASTEXITCODE): docker $($Arguments -join ' ')`n$($output -join [Environment]::NewLine)" }
    return @($output)
}

function Get-DockerStorageDrive {
    $contextOutput = @(& docker context inspect --format '{{json .Endpoints.docker}}' 2>&1)
    if ($LASTEXITCODE -ne 0 -or -not $contextOutput) { throw "Cannot establish the selected Docker endpoint: $($contextOutput -join ' ')" }
    try { $endpoint = ($contextOutput -join "`n") | ConvertFrom-Json } catch { throw 'Cannot parse the selected Docker endpoint.' }
    if ([string]$endpoint.Host -notmatch '(?i)^npipe://') { throw 'The selected Docker context is not a verified local Windows Docker endpoint; storage-drive preflight fails closed.' }
    $infoOutput = @(& docker info --format '{{json .}}' 2>&1)
    if ($LASTEXITCODE -ne 0 -or -not $infoOutput) { throw "Cannot establish the local Docker storage location: docker info failed. $($infoOutput -join ' ')" }
    try { $info = ($infoOutput -join "`n") | ConvertFrom-Json } catch { throw 'Cannot parse Docker engine information to establish its storage location.' }
    $dockerRoot = [string]$info.DockerRootDir
    if ([string]$info.OSType -eq 'windows' -and $dockerRoot -match '^[a-zA-Z]:[\\/]') { return [IO.Path]::GetPathRoot([IO.Path]::GetFullPath($dockerRoot)) }
    $settingsFiles = @((Join-Path $env:APPDATA 'Docker/settings-store.json'),(Join-Path $env:APPDATA 'Docker/settings.json'),(Join-Path $env:LOCALAPPDATA 'Docker/settings-store.json'),(Join-Path $env:LOCALAPPDATA 'Docker/settings.json')) | Where-Object { $_ -and (Test-Path -LiteralPath $_ -PathType Leaf) }
    $locations = [Collections.Generic.List[string]]::new()
    function Find-DiskImageLocation($Node) {
        if ($null -eq $Node) { return }
        foreach ($property in $Node.PSObject.Properties) {
            if ($property.Name -match '(?i)diskImageLocation|diskImagePath' -and $property.Value -is [string] -and -not [string]::IsNullOrWhiteSpace($property.Value)) { $locations.Add([string]$property.Value) }
            if ($property.Value -is [System.Collections.IEnumerable] -and $property.Value -isnot [string]) { foreach ($item in $property.Value) { Find-DiskImageLocation $item } }
            elseif ($property.Value -is [pscustomobject]) { Find-DiskImageLocation $property.Value }
        }
    }
    foreach ($file in $settingsFiles) { try { Find-DiskImageLocation (Get-Content -Raw -LiteralPath $file | ConvertFrom-Json) } catch { throw "Cannot read Docker Desktop storage settings: $file" } }
    $candidates = [Collections.Generic.List[string]]::new()
    $configuredLocations = $locations.Count -gt 0
    foreach ($location in $locations) {
        if ([IO.Path]::GetExtension($location) -ieq '.vhdx') { $candidates.Add($location) }
        else { foreach ($leaf in @('docker_data.vhdx','ext4.vhdx')) { $candidates.Add((Join-Path $location $leaf)) } }
    }
    if (-not $configuredLocations) { foreach ($candidate in @((Join-Path $env:LOCALAPPDATA 'Docker/wsl/disk/docker_data.vhdx'),(Join-Path $env:LOCALAPPDATA 'Docker/wsl/data/ext4.vhdx'))) { $candidates.Add($candidate) } }
    $existingVhds = @($candidates | Sort-Object -Unique | Where-Object { Test-Path -LiteralPath $_ -PathType Leaf })
    if ($existingVhds.Count -eq 1) { return Get-VerifiedDockerStorageDrive ([string]$existingVhds[0]) }
    if ($existingVhds.Count -gt 1) { throw 'Multiple Docker Desktop data VHDX files are present and settings do not identify the active one; recovery acceptance is refused.' }
    if ($dockerRoot -match '^[a-zA-Z]:[\\/]') { return [IO.Path]::GetPathRoot([IO.Path]::GetFullPath($dockerRoot)) }
    throw 'Cannot establish the Docker Desktop data VHDX or local Docker storage drive; recovery acceptance is refused.'
}

function Test-OwnedStorageSource([string]$Source) {
    $root = [IO.Path]::GetFullPath($storageRoot).Replace('\','/').TrimEnd('/').ToLowerInvariant()
    $actual = $Source.Replace('\','/').TrimEnd('/').ToLowerInvariant()
    $candidates = @($root)
    if ($root -match '^([a-z]):/(.*)$') { $candidates += "/run/desktop/mnt/host/$($matches[1])/$($matches[2])", "/host_mnt/$($matches[1])/$($matches[2])" }
    foreach ($candidate in $candidates) { if ($actual.StartsWith($candidate + '/', [StringComparison]::OrdinalIgnoreCase)) { return $true } }
    return $false
}

function Assert-ContainersAbsent {
    foreach ($name in $names) {
        $output = @(& docker inspect --format '{{json .}}' $name 2>&1)
        if ($LASTEXITCODE -eq 0) { throw "Owned recovery container remains: $name" }
        if (($output -join ' ') -notmatch '(?i)no such (object|container)') { throw "Cannot prove recovery container absence for '$name': $($output -join ' ')" }
    }
}

function Invoke-Sql {
    param([string]$Container, [string]$Sql, [string]$Database = "postgres")
    return ((Invoke-DockerChecked @("exec", $Container, "psql", "--username=postgres", "--dbname=$Database", "--tuples-only", "--no-align", "--set=ON_ERROR_STOP=1", "--command=$Sql")) -join "`n").Trim()
}

function Invoke-ScriptChecked {
    param([Parameter(Mandatory = $true)][string]$Path, [Parameter(Mandatory = $true)][string[]]$Arguments)
    $output = @(& pwsh -NoProfile -File $Path @Arguments 2>&1)
    if ($output) { $output | Out-Host }
    if ($LASTEXITCODE -ne 0) { throw "Recovery helper failed with exit code $($LASTEXITCODE): $Path`n$($output -join "`n")" }
}

function Invoke-ExpectedScriptFailure {
    param([Parameter(Mandatory = $true)][string]$Path, [Parameter(Mandatory = $true)][string[]]$Arguments, [Parameter(Mandatory = $true)][string]$ExpectedReason)
    $output = @(& pwsh -NoProfile -File $Path @Arguments 2>&1)
    $text = ((($output -join "`n") -replace "`e\[[0-?]*[ -/]*[@-~]", "") -replace '\s+', ' ')
    if ($LASTEXITCODE -eq 0) { throw "Expected recovery helper failure unexpectedly succeeded: $Path" }
    if ($text -notmatch $ExpectedReason) { throw "Expected failure reason '$ExpectedReason' was not observed. Actual output: $text" }
}

function Wait-Postgres {
    param([string]$Container, [int]$Seconds = 45)
    $consecutiveReady = 0
    for ($i = 0; $i -lt ($Seconds * 2); $i++) {
        try {
            Invoke-DockerChecked @("exec", $Container, "pg_isready", "--username=postgres", "--dbname=postgres") | Out-Null
            Invoke-DockerChecked @("exec", $Container, "psql", "--username=postgres", "--dbname=postgres", "--command=select 1") | Out-Null
            $consecutiveReady++
            if ($consecutiveReady -ge 2) { return }
        }
        catch { $consecutiveReady = 0 }
        Start-Sleep -Milliseconds 500
    }
    throw "PostgreSQL container did not become ready: $Container"
}

function Start-Postgres {
    param([string]$Name, [string]$Data, [string]$Wal, [int]$HostPort, [string]$Base, [switch]$Recovery)
    foreach ($path in @($Data, $Wal, $Base) | Where-Object { -not [string]::IsNullOrWhiteSpace($_) }) { Assert-NoReparsePointInPath $path }
    $args = @("run", "-d", "--rm", "--name", $Name, "--label", "todir.recovery.test=$testId", "--label", "todir.recovery.disposable=true", "-e", "POSTGRES_PASSWORD=postgres", "-e", "POSTGRES_DB=postgres", "-p", "127.0.0.1:${HostPort}:5432", "--mount", "type=bind,source=$Data,target=/var/lib/postgresql", "--mount", "type=bind,source=$Wal,target=/wal")
    if (-not [string]::IsNullOrWhiteSpace($Base)) { $args += @("--mount", "type=bind,source=$Base,target=/base") }
    $args += @($PostgresImage, "-c", "listen_addresses=*", "-c", "max_connections=100")
    if (-not $Recovery) { $args += @("-c", "wal_level=replica", "-c", "archive_mode=on", "-c", "archive_command=test ! -f /wal/%f && dd if=%p of=/wal/%f bs=16M conv=sync") }
    Invoke-DockerChecked $args | Out-Null
    $details = (Invoke-DockerChecked @("inspect", $Name, "--format", "{{json .}}") | Select-Object -First 1) | ConvertFrom-Json
    $expectedBinds = if ([string]::IsNullOrWhiteSpace($Base)) { 2 } else { 3 }
    if (@($details.Mounts | Where-Object { $_.Type -eq 'volume' }).Count -ne 0 -or
        @($details.Mounts | Where-Object { $_.Type -eq 'bind' }).Count -ne $expectedBinds) {
        throw "Recovery container must use only its test-owned bind mounts: $Name"
    }
    Wait-Postgres $Name
}

function Stop-Disposable {
    param([string]$Name)
    $raw = & docker inspect --format '{{json .}}' $Name 2>$null
    if ($LASTEXITCODE -ne 0) {
        $message = $raw -join ' '
        if ($message -match '(?i)no such (object|container)') { $global:LASTEXITCODE = 0; return }
        throw "Cannot prove recovery container state: $message"
    }
    if (-not $raw) { throw "Docker returned no inspection data for $Name" }
    $details = ($raw -join "") | ConvertFrom-Json
    if ($details.Config.Labels.'todir.recovery.test' -ne $testId -or $details.Config.Labels.'todir.recovery.disposable' -ne 'true') {
        throw "Refusing to remove a recovery container without exact test-ID ownership: $Name"
    }
    $mounts = @($details.Mounts)
    if (@($mounts | Where-Object { $_.Type -ne 'bind' }).Count -ne 0 -or $mounts.Count -lt 2 -or
        @($mounts | Where-Object { $_.Destination -notin @('/var/lib/postgresql','/wal','/base') -or -not (Test-OwnedStorageSource ([string]$_.Source)) }).Count -ne 0) {
        throw "Recovery container mounts are not exclusively owned by test ID ${testId}: $Name"
    }
    & docker rm --force $Name 2>$null | Out-Null
    if ($LASTEXITCODE -ne 0) { throw "Failed to remove owned recovery container: $Name" }
    $global:LASTEXITCODE = 0
}

function Remove-StaleOwnedContainers {
    foreach ($name in $names) {
        $raw = & docker inspect --format '{{json .}}' $name 2>$null
        if ($LASTEXITCODE -ne 0 -or -not $raw) { continue }
        $details = ($raw -join "") | ConvertFrom-Json
        if ($details.Config.Labels.'todir.recovery.test' -ne $testId -or $details.Config.Labels.'todir.recovery.disposable' -ne 'true') {
            throw "Refusing stale recovery cleanup without exact test-ID ownership: $name"
        }
        if ($details.State.Running) { throw "Refusing to reuse active recovery resources for test ID ${testId}: $name" }
        $mounts = @($details.Mounts)
        if (@($mounts | Where-Object { $_.Type -ne 'bind' }).Count -ne 0 -or $mounts.Count -lt 2 -or
            @($mounts | Where-Object { $_.Destination -notin @('/var/lib/postgresql','/wal','/base') -or -not (Test-OwnedStorageSource ([string]$_.Source)) }).Count -ne 0) {
            throw "Refusing stale recovery cleanup for mounts not owned by test ID ${testId}: $name"
        }
        & docker rm --force $name 2>$null | Out-Null
        if ($LASTEXITCODE -ne 0) { throw "Failed to remove stale owned recovery container: $name" }
    }
}

function Copy-Tree {
    param([string]$Source, [string]$Destination)
    New-Item -ItemType Directory -Force -Path $Destination | Out-Null
    foreach ($item in Get-ChildItem -LiteralPath $Source -Force) { Copy-Item -LiteralPath $item.FullName -Destination $Destination -Recurse -Force }
}

function Copy-BaseData {
    param([string]$Base, [string]$DestinationRoot)
    $destination = Join-Path $DestinationRoot "18/docker"
    New-Item -ItemType Directory -Force -Path $destination | Out-Null
    foreach ($item in Get-ChildItem -LiteralPath $Base -Force) { Copy-Item -LiteralPath $item.FullName -Destination $destination -Recurse -Force }
    return $destination
}

function Configure-RecoveryTarget {
    param([string]$Data, [string]$TargetLine)
    New-Item -ItemType File -Force -Path (Join-Path $Data "recovery.signal") | Out-Null
    @("restore_command = 'cp /wal/%f %p'", $TargetLine, "recovery_target_action = 'promote'", "recovery_target_timeline = 'latest'") | Set-Content -LiteralPath (Join-Path $Data "postgresql.auto.conf") -Encoding ASCII
}

function Start-RecoveryTarget {
    param([string]$Name, [string]$Data, [string]$Wal, [int]$HostPort)
    Assert-NoReparsePointInPath $Data
    Assert-NoReparsePointInPath $Wal
    $args = @("run", "-d", "--rm", "--name", $Name, "--label", "todir.recovery.test=$testId", "--label", "todir.recovery.disposable=true", "-p", "127.0.0.1:${HostPort}:5432", "--mount", "type=bind,source=$Data,target=/var/lib/postgresql", "--mount", "type=bind,source=$Wal,target=/wal", $PostgresImage, "-c", "listen_addresses=*")
    Invoke-DockerChecked $args | Out-Null
    $details = (Invoke-DockerChecked @("inspect", $Name, "--format", "{{json .}}") | Select-Object -First 1) | ConvertFrom-Json
    if (@($details.Mounts | Where-Object { $_.Type -eq 'volume' }).Count -ne 0 -or
        @($details.Mounts | Where-Object { $_.Type -eq 'bind' }).Count -ne 2) {
        throw "Recovery target must use only its test-owned bind mounts: $Name"
    }
}

function Wait-RecoveryFailure {
    param([string]$Container, [string]$ExpectedPattern, [int]$Seconds = 180)
    $lastLog = ""
    for ($i = 0; $i -lt $Seconds; $i++) {
        $lastLog = ((& docker logs $Container 2>&1) -join "`n")
        if ($lastLog -match $ExpectedPattern) { return $lastLog }
        $status = ((& docker inspect --format '{{.State.Status}}' $Container 2>$null) -join "").Trim()
        if ($status -in @("exited", "dead")) { break }
        Start-Sleep -Seconds 1
    }
    throw "Recovery container '$Container' did not produce the expected failure '$ExpectedPattern'. Actual recovery log: $lastLog"
}

function Wait-Archive {
    param([string]$Path, [int]$Minimum = 1, [int]$Seconds = 30)
    for ($i = 0; $i -lt ($Seconds * 2); $i++) { if ((@(Get-ChildItem -LiteralPath $Path -File -ErrorAction SilentlyContinue)).Count -ge $Minimum) { return }; Start-Sleep -Milliseconds 500 }
    throw "WAL archive did not reach the expected minimum file count."
}

function Assert-RecoveryReady {
    param([string]$Container, [int]$Seconds = 180)
    Wait-Postgres $Container $Seconds
    $baseline = Invoke-Sql $Container "select count(*) from recovery_test.recovery_probe where phase='baseline'"
    $target = Invoke-Sql $Container "select count(*) from recovery_test.recovery_probe where phase='target'"
    $post = Invoke-Sql $Container "select count(*) from recovery_test.recovery_probe where phase='post-target'"
    if ($baseline -ne '1' -or $target -ne '1') { throw "Recovered database is missing baseline or target commit." }
    return [ordered]@{ baseline = [int]$baseline; target = [int]$target; postTarget = [int]$post }
}

function Invoke-ApiHealthSmoke {
    param([int]$DatabasePort, [int]$HttpPort)
    $stdout = Join-Path $storageRoot "api-smoke.stdout.log"; $stderr = Join-Path $storageRoot "api-smoke.stderr.log"
    $saved = @{}
    foreach ($name in @("ASPNETCORE_ENVIRONMENT", "ASPNETCORE_URLS", "TODIR_DATABASE_CONNECTION", "TODIR_RABBITMQ_HOST")) { $saved[$name] = [Environment]::GetEnvironmentVariable($name) }
    $process = $null
    try {
        $env:ASPNETCORE_ENVIRONMENT = "Development"
        $env:ASPNETCORE_URLS = "http://127.0.0.1:$HttpPort"
        $env:TODIR_DATABASE_CONNECTION = "Host=127.0.0.1;Port=$DatabasePort;Database=postgres;Username=erp_app;Password=recovery-app-only"
        $env:TODIR_RABBITMQ_HOST = ""
        $process = Start-Process -FilePath "dotnet" -WorkingDirectory $repositoryRoot -ArgumentList @((Join-Path $repositoryRoot "backend/Api/bin/Release/net10.0/Api.dll")) -RedirectStandardOutput $stdout -RedirectStandardError $stderr -PassThru
        $ready = $false
        for ($attempt = 0; $attempt -lt 90; $attempt++) {
            if ($process.HasExited) { throw "API exited before health readiness; inspect $stderr." }
            try { $response = Invoke-WebRequest -Uri "http://127.0.0.1:$HttpPort/health/ready" -UseBasicParsing -TimeoutSec 2; if ($response.StatusCode -eq 200) { $ready = $true; break } } catch { }
            Start-Sleep -Seconds 1
        }
        if (-not $ready) { throw "Restored API did not reach /health/ready within the bounded smoke window." }
    }
    finally {
        if ($null -ne $process -and -not $process.HasExited) { Stop-Process -Id $process.Id -Force -ErrorAction SilentlyContinue }
        foreach ($entry in $saved.GetEnumerator()) { if ($null -eq $entry.Value) { Remove-Item "Env:$($entry.Key)" -ErrorAction SilentlyContinue } else { Set-Item "Env:$($entry.Key)" $entry.Value } }
    }
}

try {
    if (-not (Get-Command docker -ErrorAction SilentlyContinue)) { throw "Docker is required for the isolated recovery drill." }
    if (Test-Path -LiteralPath $storageRoot) {
        Assert-NoReparsePointInPath $storageRoot
        Assert-NoReparsePointInPath $storageOwnership
        if (-not (Test-Path -LiteralPath $storageOwnership -PathType Leaf) -or (Get-Content -Raw -LiteralPath $storageOwnership) -ne $testId) {
            throw "Refusing to reuse recovery storage without the exact test-ID ownership marker: $storageRoot"
        }
        Assert-NoReparsePointInPath $storageOwnership
    }
    $staleFound = $false
    foreach ($name in $names) { $probe = @(& docker inspect --format '{{json .}}' $name 2>&1); if ($LASTEXITCODE -eq 0) { $staleFound = $true } elseif (($probe -join ' ') -notmatch '(?i)no such (object|container)') { throw "Cannot establish stale recovery container ownership for '$name': $($probe -join ' ')" } }
    if ($staleFound -and -not (Test-Path -LiteralPath $storageOwnership -PathType Leaf)) { throw "Matching recovery containers exist without the test-ID storage marker; refusing stale cleanup: $testId" }
    Remove-StaleOwnedContainers
    Assert-ContainersAbsent
    if (Test-Path -LiteralPath $storageRoot) {
        Assert-NoReparsePointInPath $storageRoot
        if (-not (Test-Path -LiteralPath $storageOwnership -PathType Leaf) -or (Get-Content -Raw -LiteralPath $storageOwnership) -ne $testId) {
            throw "Refusing to remove recovery storage without the exact test-ID ownership marker: $storageRoot"
        }
        Remove-Item -LiteralPath $storageRoot -Recurse -Force
    }
    Assert-NoReparsePointInPath $evidence
    Assert-NoReparsePointInPath $storageRoot
    New-Item -ItemType Directory -Force -Path $evidence, $storageRoot | Out-Null
    Set-Content -LiteralPath $ownership -Value $testId -NoNewline
    Set-Content -LiteralPath $storageOwnership -Value $testId -NoNewline
    Assert-NoReparsePointInPath $evidence
    Assert-NoReparsePointInPath $storageRoot
    foreach ($path in @($originData, $baseData, $targetData, $latestData, $brokenData, $corruptData, $archive, $brokenArchive, $corruptArchive, $backupRepository)) { New-Item -ItemType Directory -Force -Path $path | Out-Null }
    Start-Postgres $origin $originData $archive $port $baseData
    if (-not $SkipApplicationMigration) {
        $previousMigratorConnection = $env:TODIR_MIGRATOR_CONNECTION; $previousRepositoryRoot = $env:TODIR_REPOSITORY_ROOT; $previousRuntimePassword = $env:TODIR_RUNTIME_PASSWORD; $previousDotnetEnvironment = $env:DOTNET_ENVIRONMENT
        try {
            $env:TODIR_MIGRATOR_CONNECTION = "Host=127.0.0.1;Port=$port;Database=postgres;Username=postgres;Password=postgres"
            $env:TODIR_REPOSITORY_ROOT = $repositoryRoot
            $env:TODIR_RUNTIME_PASSWORD = "recovery-app-only"
            $env:DOTNET_ENVIRONMENT = "Development"
            $migrationOutput = & dotnet run --project (Join-Path $repositoryRoot "backend/DbMigrator/DbMigrator.csproj") --configuration Release --no-restore --no-build 2>&1
            $migrationOutput | Out-Host
            if ($LASTEXITCODE -ne 0) { throw "Isolated database migration failed with exit code $LASTEXITCODE." }
        }
        finally {
            if ($null -eq $previousMigratorConnection) { Remove-Item Env:TODIR_MIGRATOR_CONNECTION -ErrorAction SilentlyContinue } else { $env:TODIR_MIGRATOR_CONNECTION = $previousMigratorConnection }
            if ($null -eq $previousRepositoryRoot) { Remove-Item Env:TODIR_REPOSITORY_ROOT -ErrorAction SilentlyContinue } else { $env:TODIR_REPOSITORY_ROOT = $previousRepositoryRoot }
            if ($null -eq $previousRuntimePassword) { Remove-Item Env:TODIR_RUNTIME_PASSWORD -ErrorAction SilentlyContinue } else { $env:TODIR_RUNTIME_PASSWORD = $previousRuntimePassword }
            if ($null -eq $previousDotnetEnvironment) { Remove-Item Env:DOTNET_ENVIRONMENT -ErrorAction SilentlyContinue } else { $env:DOTNET_ENVIRONMENT = $previousDotnetEnvironment }
        }
    }
    $probeBootstrap = if ($SkipApplicationMigration) { "create role erp_app login password 'recovery-app-only' nosuperuser nocreatedb nocreaterole noreplication nobypassrls;" } else { "" }
    Invoke-Sql $origin "$probeBootstrap create schema recovery_test; create table recovery_test.recovery_probe(phase text primary key, committed_at timestamptz not null default clock_timestamp()); create table recovery_test.tenant_probe(tenant_id uuid primary key, value text not null); alter table recovery_test.tenant_probe enable row level security; alter table recovery_test.tenant_probe force row level security; create policy tenant_probe_isolation on recovery_test.tenant_probe using (tenant_id = nullif(current_setting('app.tenant_id', true),'')::uuid); grant usage on schema recovery_test to erp_app; grant select on recovery_test.tenant_probe to erp_app; insert into recovery_test.tenant_probe values ('$tenantA','A'),('$tenantB','B'); insert into recovery_test.recovery_probe(phase) values ('baseline');" | Out-Null
    $backupPath = Join-Path $backupRepository "erp-logical.dump"
    $env:TODIR_BACKUP_ENCRYPTION_KEY = $key
    Invoke-ScriptChecked (Join-Path $scriptRoot "backup.ps1") @("-Container", $origin, "-Database", "postgres", "-OutputPath", $backupPath, "-RequireEncryption")
    if (-not (Test-Path -LiteralPath "$backupPath.manifest.json")) { throw "Logical backup manifest was not created." }
    $backupManifest = Get-Content -Raw -LiteralPath "$backupPath.manifest.json" | ConvertFrom-Json
    $results.backupId = [string]$backupManifest.backupId
    $results.postgresVersion = [string]$backupManifest.postgresVersion
    $results.checks.logicalBackup = "PASS"
    Invoke-ScriptChecked (Join-Path $scriptRoot "restore-verify.ps1") @("-Container", $origin, "-Database", "postgres", "-BackupPath", $backupPath, "-AllowDisposableRestore", "-VerificationSchema", "recovery_test", "-VerificationTable", "recovery_probe", "-EvidencePath", (Join-Path $evidence "logical-restore.json"))
    $results.checks.logicalRestore = "PASS"
    try { $env:TODIR_BACKUP_ENCRYPTION_KEY = $wrongKey; Invoke-ExpectedScriptFailure (Join-Path $scriptRoot "restore-verify.ps1") @("-Container", $origin, "-Database", "postgres", "-BackupPath", $backupPath, "-AllowDisposableRestore") 'authentication tag did not match'; $results.checks.wrongKeyRejected = "PASS" } finally { $env:TODIR_BACKUP_ENCRYPTION_KEY = $key }
    Invoke-ExpectedScriptFailure (Join-Path $scriptRoot "restore-verify.ps1") @("-Container", $origin, "-Database", "postgres", "-BackupPath", $backupPath) 'requires -AllowDisposableRestore'; $results.checks.unsafeRestoreRejected = "PASS"
    Invoke-ExpectedScriptFailure (Join-Path $scriptRoot "backup.ps1") @("-Container", $origin, "-Database", "missing_database", "-OutputPath", (Join-Path $backupRepository "failed.dump")) 'database.*missing_database.*does not exist'; $results.checks.failedBackupDetected = "PASS"

    Invoke-DockerChecked @("exec", $origin, "pg_basebackup", "--username=postgres", "--pgdata=/base", "--format=plain", "--wal-method=stream", "--progress") | Out-Null
    Get-ChildItem -LiteralPath $archive -File -ErrorAction SilentlyContinue | Remove-Item -Force
    Invoke-Sql $origin "insert into recovery_test.recovery_probe(phase) values ('target');" | Out-Null
    Invoke-Sql $origin "select pg_create_restore_point('$targetMarker');" | Out-Null
    Invoke-Sql $origin "insert into recovery_test.recovery_probe(phase) values ('post-target');" | Out-Null
    $latestLsn = Invoke-Sql $origin "select pg_current_wal_lsn();"
    Invoke-Sql $origin "create table recovery_test.wal_padding(value text not null); insert into recovery_test.wal_padding select repeat('x',8000) from generate_series(1,5000);" | Out-Null
    Invoke-Sql $origin "select pg_switch_wal();" | Out-Null
    Invoke-Sql $origin "select pg_switch_wal();" | Out-Null
    Wait-Archive $archive
    $results.walTarget = [ordered]@{ restorePoint = $targetMarker; latestLsn = $latestLsn; archiveFiles = @((Get-ChildItem -LiteralPath $archive -File)).Count }
    $results.recoveryTarget = $targetMarker
    Stop-Disposable $origin

    $targetPgData = Copy-BaseData $baseData $targetData; Configure-RecoveryTarget $targetPgData "recovery_target_name = '$targetMarker'"; Start-RecoveryTarget $target $targetData $archive $targetPort
    $targetValues = Assert-RecoveryReady $target
    $results.checks.pitr = "PASS"; $results.pitr = $targetValues
    Stop-Disposable $target; Remove-Item -LiteralPath $targetData -Recurse -Force; New-Item -ItemType Directory -Force -Path $targetData | Out-Null

    $latestPgData = Copy-BaseData $baseData $latestData; Configure-RecoveryTarget $latestPgData "recovery_target_lsn = '$latestLsn'"; Start-RecoveryTarget $latestTarget $latestData $archive $latestPort
    Wait-Postgres $latestTarget 180; if ((Invoke-Sql $latestTarget "select count(*) from recovery_test.recovery_probe where phase='post-target'") -ne '1') { throw "Latest archived WAL recovery did not contain the latest commit." }
    $results.checks.latestArchivedPoint = "PASS"

    $runtimeCheck = ((Invoke-Sql $latestTarget "set role erp_app; select set_config('app.tenant_id','$tenantA',false); select count(*) from recovery_test.tenant_probe where tenant_id='$tenantB';") -split "`n" | Select-Object -Last 1).Trim()
    if ($runtimeCheck -ne '0') { throw "Runtime role crossed the tenant RLS boundary after restore." }
    $rlsEvidence = Invoke-Sql $latestTarget "select count(*) from pg_class c join pg_namespace n on n.oid=c.relnamespace where c.relforcerowsecurity and n.nspname='recovery_test';"
    if ($rlsEvidence -ne '1') { throw "FORCE RLS was not restored." }
    $results.checks.runtimeRoleRls = "PASS"
    Invoke-ApiHealthSmoke $latestPort $apiPort
    $results.checks.restoredApiHealth = "PASS"
    Stop-Disposable $latestTarget; Remove-Item -LiteralPath $latestData -Recurse -Force; New-Item -ItemType Directory -Force -Path $latestData | Out-Null

    $brokenPgData = Copy-BaseData $baseData $brokenData; New-Item -ItemType Directory -Force -Path $brokenArchive | Out-Null
    Configure-RecoveryTarget $brokenPgData "recovery_target_name = '$targetMarker'"
    Start-RecoveryTarget $brokenTarget $brokenData $brokenArchive $brokenPort; Start-Sleep -Seconds 8
    $brokenLog = Wait-RecoveryFailure $brokenTarget 'could not open file|requested WAL segment|waiting for WAL|could not restore file|cannot stat|archive file|recovery ended before configured recovery target was reached|could not find recovery target'
    Stop-Disposable $brokenTarget
    $results.checks.missingWalRejected = "PASS"

    $corruptPgData = Copy-BaseData $baseData $corruptData; Copy-Tree $archive $corruptArchive
    $corruptWalFiles = @(Get-ChildItem -LiteralPath $corruptArchive -File | Where-Object { $_.Length -gt 0 -and $_.Name -match '^[0-9A-F]{24}$' })
    if ($corruptWalFiles.Count -eq 0) { throw "No archived WAL segment was available for corruption testing." }
    $corruptWalFile = $corruptWalFiles | Sort-Object Name | Select-Object -Last 1
    $corruptBytes = [IO.File]::ReadAllBytes($corruptWalFile.FullName)
    $corruptBytes[0] = $corruptBytes[0] -bxor 255
    [IO.File]::WriteAllBytes($corruptWalFile.FullName, $corruptBytes)
    Configure-RecoveryTarget $corruptPgData "recovery_target_name = '$targetMarker'"
    Start-RecoveryTarget $corruptTarget $corruptData $corruptArchive $corruptPort
    $corruptLog = Wait-RecoveryFailure $corruptTarget 'invalid record|PANIC|could not restore file|unexpected pageaddr|invalid resource manager ID|invalid resource manager|invalid magic|WAL file.*invalid|incorrect resource manager'
    Stop-Disposable $corruptTarget
    $results.checks.corruptWalRejected = "PASS"

    $results.durationSeconds = ([DateTimeOffset]::UtcNow - $testStarted).TotalSeconds
    $results.status = "verified"
    Write-Output ($results | ConvertTo-Json -Depth 8)
}
catch {
    $message = [string]$_.Exception.Message
    $message = $message -replace '(?i)(password|secret|token|credential|encryption key|backup key)[^\r\n;]*', '$1=[REDACTED]'
    $message = $message -replace '[A-Za-z0-9+/]{40,}={0,2}', '[REDACTED]'
    $failure = [ordered]@{ type = $_.Exception.GetType().FullName; message = $message }
    $results.failure = $failure
    throw
}
finally {
    try {
    $results.durationSeconds = ([DateTimeOffset]::UtcNow - $testStarted).TotalSeconds
    if ($results.status -eq "verified") { $results.finalAcceptance = "PASS" } else { $results.status = "failed"; $results.finalAcceptance = "FAIL" }
    if ($null -ne $failure) { $results.failure = $failure }
    if ((Test-Path -LiteralPath $evidence -PathType Container) -and (Test-Path -LiteralPath $ownership -PathType Leaf) -and ((Get-Content -Raw -LiteralPath $ownership) -eq $testId)) {
        $results | ConvertTo-Json -Depth 8 | Set-Content -LiteralPath (Join-Path $evidence "recovery-evidence.json") -Encoding UTF8
    }
    if ($null -eq $previousBackupKey) { Remove-Item Env:TODIR_BACKUP_ENCRYPTION_KEY -ErrorAction SilentlyContinue } else { $env:TODIR_BACKUP_ENCRYPTION_KEY = $previousBackupKey }
    $cleanupErrors = [Collections.Generic.List[string]]::new()
    foreach ($name in $names) { try { Stop-Disposable $name } catch { $cleanupErrors.Add($_.Exception.Message) } }
    if ($cleanupErrors.Count -eq 0) {
        try { Assert-ContainersAbsent } catch { $cleanupErrors.Add($_.Exception.Message) }
    }
    if ($cleanupErrors.Count -eq 0 -and (Test-Path -LiteralPath $storageRoot -PathType Container)) {
        if ((Test-Path -LiteralPath $storageOwnership -PathType Leaf) -and (Get-Content -Raw -LiteralPath $storageOwnership) -eq $testId) {
            try { Remove-Item -LiteralPath $storageRoot -Recurse -Force; if (Test-Path -LiteralPath $storageRoot) { throw "Recovery storage remains after cleanup: $storageRoot" } }
            catch { $cleanupErrors.Add($_.Exception.Message) }
        } else { $cleanupErrors.Add("Refusing to remove recovery storage without its exact test-ID marker: $storageRoot") }
    } elseif ($cleanupErrors.Count -gt 0) { $cleanupErrors.Add("Preserved recovery storage because container absence was not proven: $storageRoot") }
    if ($cleanupErrors.Count -gt 0) { throw "Recovery cleanup failed: $($cleanupErrors -join '; ')" }
    } finally {
        try { $testMutex.ReleaseMutex() } catch { }
        $testMutex.Dispose()
    }
}
