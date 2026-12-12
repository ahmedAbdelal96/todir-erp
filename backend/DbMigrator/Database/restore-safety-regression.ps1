[CmdletBinding()]
param(
    [string]$EvidenceRoot = (Join-Path (Get-Location) ("artifacts/recovery-safety-" + [Guid]::NewGuid().ToString('N'))),
    [string]$PostgresImage = "postgres:18",
    [ValidatePattern('^recovery-[a-f0-9]{32}$')]
    [string]$TestId = ("recovery-" + [Guid]::NewGuid().ToString('N'))
)

Set-StrictMode -Version Latest
$ErrorActionPreference = "Stop"
. (Join-Path $PSScriptRoot "local-postgres-acceptance-safety.ps1")
$scriptRoot = Split-Path -Parent $PSCommandPath
$repositoryRoot = (Resolve-Path (Join-Path $scriptRoot "../../..")).Path
$evidence = [IO.Path]::GetFullPath($EvidenceRoot)
$allowedRoot = [IO.Path]::GetFullPath((Join-Path $repositoryRoot "artifacts"))
if (-not ($evidence.StartsWith($allowedRoot + [IO.Path]::DirectorySeparatorChar, [StringComparison]::OrdinalIgnoreCase))) { throw "EvidenceRoot must be under the ignored repository artifacts directory." }
if (Test-Path -LiteralPath $evidence) { throw "EvidenceRoot already exists; refusing to reuse safety evidence." }
$testId = $TestId
$ownerPath = Join-Path $evidence ".recovery-owner"
$storageBase = [IO.Path]::GetFullPath((Join-Path ([IO.Path]::GetTempPath()) 'todir-erp-acceptance'))
$storageRoot = [IO.Path]::GetFullPath((Join-Path $storageBase $testId))
$storageOwner = Join-Path $storageRoot '.recovery-safety-owner'
$container = "recovery-safety-$($testId -replace '[^a-zA-Z0-9_.-]', '-')"
$unrecognized = "$container-unrecognized"
$unrecognizedStorage = Join-Path $storageRoot 'unrecognized-data'
$port = 19000 + (Get-Random -Minimum 100 -Maximum 700)
$existingDatabase = "recovery_verify_$([Guid]::NewGuid().ToString('N'))"
$backupPath = Join-Path $storageRoot "backup.dump"
$containerCreated = $false; $unrecognizedCreated = $false; $existingCreated = $false
$keyBytes = [byte[]]::new(32); [Security.Cryptography.RandomNumberGenerator]::Fill($keyBytes); $key = [Convert]::ToBase64String($keyBytes)
$previousKey = $env:TODIR_BACKUP_ENCRYPTION_KEY
$results = [ordered]@{ testId = $testId; commit = ((git -C $repositoryRoot rev-parse HEAD).Trim()); postgresImage = $PostgresImage; postgresVersion = $null; backupId = $null; status = "failed"; checks = [ordered]@{}; failure = $null }
$started = [DateTimeOffset]::UtcNow
$cleanupErrors = [Collections.Generic.List[string]]::new()
Assert-NoReparsePointInPath $evidence
Assert-NoReparsePointInPath $storageRoot
$mutexHash = [Convert]::ToHexString([Security.Cryptography.SHA256]::HashData([Text.Encoding]::UTF8.GetBytes($testId)))
$testMutex = [Threading.Mutex]::new($false, "Global\TodirAcceptance-$mutexHash")
try { if (-not $testMutex.WaitOne(0)) { $testMutex.Dispose(); throw "Recovery test ID is already in use: $testId" } }
catch [Threading.AbandonedMutexException] { }

function Invoke-DockerChecked {
    param([Parameter(Mandatory = $true)][string[]]$Arguments)
    $output = & docker @Arguments 2>&1
    if ($LASTEXITCODE -ne 0) { throw "Docker command failed (exit $LASTEXITCODE)." }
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
function Test-ExpectedBindSource([string]$Actual, [string]$Expected) {
    $expectedFull = [IO.Path]::GetFullPath($Expected).Replace('\','/').TrimEnd('/').ToLowerInvariant()
    $actualNormalized = $Actual.Replace('\','/').TrimEnd('/').ToLowerInvariant()
    $candidates = @($expectedFull)
    if ($expectedFull -match '^([a-z]):/(.*)$') { $candidates += "/run/desktop/mnt/host/$($matches[1])/$($matches[2])", "/host_mnt/$($matches[1])/$($matches[2])" }
    return $actualNormalized -in $candidates
}
function Test-ContainerAbsent([string]$Name) {
    $output = @(& docker inspect --format '{{json .}}' $Name 2>&1)
    if ($LASTEXITCODE -eq 0) { return $false }
    if (($output -join ' ') -match '(?i)no such (object|container)') { return $true }
    throw "Cannot prove test container absence for '$Name': $($output -join ' ')"
}
function Assert-TestStorageAbsent {
    Assert-NoReparsePointInPath $storageRoot
    foreach ($name in @($container,$unrecognized)) { if (-not (Test-ContainerAbsent $name)) { throw "Refusing to delete test storage while a test container remains: $name" } }
}
function Stop-TestContainer {
    param([string]$Name, [bool]$DisposableApproved, [bool]$AllowRunning)
    $raw = & docker inspect --format '{{json .}}' $Name 2>$null
    if ($LASTEXITCODE -ne 0) {
        if (($raw -join ' ') -match '(?i)no such (object|container)') { $global:LASTEXITCODE = 0; return }
        throw "Cannot prove test container state: $($raw -join ' ')"
    }
    if (-not $raw) { throw "Docker returned no inspection data for $Name" }
    $details = ($raw -join "") | ConvertFrom-Json
    $approvalProperty = $details.Config.Labels.PSObject.Properties['todir.recovery.disposable']
    $actualApproval = if ($null -eq $approvalProperty) { $null } else { [string]$approvalProperty.Value }
    $expectedApproval = if ($DisposableApproved) { 'true' } else { $null }
    if ($details.Config.Labels.'todir.recovery.test' -ne $testId -or $actualApproval -ne $expectedApproval) {
        throw "Refusing to remove a container without exact test-ID ownership: $Name"
    }
    if ($details.State.Running -and -not $AllowRunning) { throw "Refusing to stop an active container during test-ID reuse: $Name" }
    $mounts = @($details.Mounts)
    $expectedSource = if ($Name -eq $container) { $storageRoot } else { $unrecognizedStorage }
    if (@($mounts | Where-Object { $_.Type -ne 'bind' }).Count -ne 0 -or $mounts.Count -ne 1 -or
        $mounts[0].Destination -ne '/var/lib/postgresql' -or -not (Test-ExpectedBindSource ([string]$mounts[0].Source) $expectedSource)) {
        throw "Refusing to remove a container whose mounts are not the exact test-owned bind path: $Name"
    }
    & docker rm --force $Name 2>$null | Out-Null
    if ($LASTEXITCODE -ne 0) { throw "Failed to remove test-owned container: $Name" }
    $remaining = & docker inspect $Name 2>$null
    if ($LASTEXITCODE -eq 0 -and $remaining) { throw "Test-owned container remains after cleanup: $Name" }
    $global:LASTEXITCODE = 0
}
function Invoke-Sql {
    param([string]$Sql, [string]$Database = "postgres", [string]$Target = $container)
    return ((Invoke-DockerChecked @("exec", $Target, "psql", "--username=postgres", "--dbname=$Database", "--tuples-only", "--no-align", "--set=ON_ERROR_STOP=1", "--command=$Sql")) -join "").Trim()
}
function Wait-Postgres {
    for ($i = 0; $i -lt 90; $i++) {
        try { Invoke-DockerChecked @("exec", $container, "pg_isready", "--username=postgres", "--dbname=postgres") | Out-Null; Invoke-Sql "select 1" | Out-Null; return } catch { Start-Sleep -Milliseconds 500 }
    }
    throw "Disposable PostgreSQL did not become ready."
}
function Invoke-ExpectedFailure {
    param([string]$Path, [string[]]$Arguments, [string]$ExpectedReason)
    $output = & pwsh -NoProfile -File $Path @Arguments 2>&1
    if ($LASTEXITCODE -eq 0) { throw "Expected helper failure unexpectedly succeeded: $Path" }
    $text = ((($output -join "`n") -replace "`e\[[0-?]*[ -/]*[@-~]", "") -replace '\s+', ' ')
    if ($text -notmatch $ExpectedReason) { throw "Expected failure reason '$ExpectedReason' was not observed. Actual output: $text" }
}

try {
    if (-not (Get-Command docker -ErrorAction SilentlyContinue)) { throw 'Docker is required for restore safety acceptance.' }
    if (Test-Path -LiteralPath $storageRoot) {
        if (-not (Test-Path -LiteralPath $storageOwner -PathType Leaf) -or (Get-Content -Raw -LiteralPath $storageOwner) -ne $testId) { throw "Refusing to reuse storage without the matching test-ID marker: $storageRoot" }
    }
    $stale = @(& docker ps -a --filter "name=^/$container$" --format '{{.Names}}')
    $staleUnrecognizedProbe = @(Invoke-DockerChecked @('ps','-a','--filter',"name=^/$unrecognized$",'--format','{{.Names}}'))
    if ((@($stale).Count -gt 0 -or $staleUnrecognizedProbe.Count -gt 0) -and -not (Test-Path -LiteralPath $storageOwner -PathType Leaf)) { throw "Matching restore-safety containers exist without the test-ID storage marker; refusing stale cleanup: $testId" }
    foreach ($name in $stale) {
        $staleDetails = ((& docker inspect $name --format '{{json .}}' 2>$null) | ConvertFrom-Json)
        $owner = $staleDetails.Config.Labels.'todir.recovery.test'
        if ($name -ne $container -or $owner -ne $testId -or $staleDetails.Config.Labels.'todir.recovery.disposable' -ne 'true') { throw "Refusing to remove a stale container without exact disposable test ownership: $name" }
        if ($staleDetails.State.Running) { throw "Refusing to reuse active restore-safety resources for test ID ${testId}: $name" }
        $staleVolumes = @($staleDetails.Mounts | Where-Object { $_.Type -eq 'volume' })
        if ($staleVolumes.Count -gt 0) {
            if ($staleVolumes.Count -ne 1 -or @($staleDetails.Mounts).Count -ne 1 -or $staleVolumes[0].Name -notmatch '^[a-f0-9]{64}$' -or $staleVolumes[0].Destination -ne '/var/lib/postgresql') { throw "Refusing to remove a stale container with a non-canonical legacy volume mount: $name" }
            $volumeInfoOutput = @(Invoke-DockerChecked @('volume','inspect',$staleVolumes[0].Name,'--format','{{json .}}'))
            $volumeInfo = ($volumeInfoOutput -join "`n") | ConvertFrom-Json
            if ($volumeInfo.Name -ne $staleVolumes[0].Name -or $volumeInfo.Driver -ne 'local' -or $volumeInfo.Scope -ne 'local' -or
                ($null -ne $volumeInfo.Labels -and @($volumeInfo.Labels.PSObject.Properties).Count -gt 0)) { throw "Refusing to remove a legacy volume without exact anonymous local-volume identity: $($staleVolumes[0].Name)" }
            $volumeUsers = @(Invoke-DockerChecked @('ps','-a','--filter',"volume=$($staleVolumes[0].Name)",'--format','{{.Names}}'))
            if ($volumeUsers.Count -ne 1 -or $volumeUsers[0].Trim() -ne $name) { throw "Refusing to remove a legacy volume attached outside its exact test container: $($staleVolumes[0].Name)" }
        } elseif (@($staleDetails.Mounts).Count -ne 1 -or $staleDetails.Mounts[0].Type -ne 'bind' -or
            $staleDetails.Mounts[0].Destination -ne '/var/lib/postgresql' -or -not (Test-ExpectedBindSource ([string]$staleDetails.Mounts[0].Source) $storageRoot)) {
            throw "Refusing stale cleanup for a container without its exact test-owned bind mount: $name"
        }
        & docker rm --force $name | Out-Null
        if ($LASTEXITCODE -ne 0) { throw "Failed to remove stale owned container: $name" }
        foreach ($volume in $staleVolumes) {
            $users = @(Invoke-DockerChecked @('ps','-a','--filter',"volume=$($volume.Name)",'--format','{{.Names}}'))
            if ($users.Count -ne 0) { throw "Stale disposable volume is still attached: $($volume.Name)" }
            $verifiedVolume = ((Invoke-DockerChecked @('volume','inspect',$volume.Name,'--format','{{json .}}')) -join "`n") | ConvertFrom-Json
            if ($verifiedVolume.Name -ne $volume.Name -or $verifiedVolume.Driver -ne 'local' -or $verifiedVolume.Scope -ne 'local' -or
                ($null -ne $verifiedVolume.Labels -and @($verifiedVolume.Labels.PSObject.Properties).Count -gt 0)) { throw "Refusing to delete a volume whose anonymous identity changed: $($volume.Name)" }
            & docker volume rm $volume.Name | Out-Null
            if ($LASTEXITCODE -ne 0) { throw "Failed to remove stale disposable volume: $($volume.Name)" }
        }
    }
    $staleUnrecognized = @(Invoke-DockerChecked @('ps','-a','--filter',"name=^/$unrecognized$",'--format','{{.Names}}'))
    foreach ($name in $staleUnrecognized) {
        $staleDetails = ((Invoke-DockerChecked @('inspect',$name,'--format','{{json .}}')) -join "`n") | ConvertFrom-Json
        $unrecognizedApproval = $staleDetails.Config.Labels.PSObject.Properties['todir.recovery.disposable']
        if ($staleDetails.Config.Labels.'todir.recovery.test' -ne $testId -or $null -ne $unrecognizedApproval -or $staleDetails.State.Running) {
            throw "Refusing to remove a stale unrecognized fixture without its exact test ID: $name"
        }
        $staleVolumes = @($staleDetails.Mounts | Where-Object { $_.Type -eq 'volume' })
        if ($staleVolumes.Count -ne 0 -or @($staleDetails.Mounts).Count -ne 1 -or $staleDetails.Mounts[0].Type -ne 'bind' -or
            $staleDetails.Mounts[0].Destination -ne '/var/lib/postgresql' -or -not (Test-ExpectedBindSource ([string]$staleDetails.Mounts[0].Source) $unrecognizedStorage)) {
            throw "Refusing to remove an unrecognized fixture without its exact test-owned bind mount: $name"
        }
        & docker rm --force $name | Out-Null
        if ($LASTEXITCODE -ne 0) { throw "Failed to remove stale test-owned fixture: $name" }
    }
    Assert-TestStorageAbsent
    if (Test-Path -LiteralPath $storageRoot) {
        Assert-NoReparsePointInPath $storageRoot
        if (-not (Test-Path -LiteralPath $storageOwner -PathType Leaf) -or (Get-Content -Raw -LiteralPath $storageOwner) -ne $testId) { throw "Refusing to remove storage without its exact test-ID marker: $storageRoot" }
        Assert-NoReparsePointInPath $storageOwner
        Remove-Item -LiteralPath $storageRoot -Recurse -Force
    }
    Assert-NoReparsePointInPath $storageRoot
    New-Item -ItemType Directory -Force -Path $storageRoot | Out-Null
    Set-Content -LiteralPath $storageOwner -Value $testId -NoNewline
    New-Item -ItemType Directory -Force -Path $unrecognizedStorage | Out-Null
    New-Item -ItemType Directory -Force -Path $evidence | Out-Null
    Set-Content -LiteralPath $ownerPath -Value $testId -NoNewline
    Assert-NoReparsePointInPath $storageRoot
    Assert-NoReparsePointInPath $unrecognizedStorage
    Assert-NoReparsePointInPath $evidence
    Invoke-DockerChecked @("run", "-d", "--rm", "--name", $container, "--label", "todir.recovery.test=$testId", "--label", "todir.recovery.disposable=true", "--mount", "type=bind,source=$storageRoot,target=/var/lib/postgresql", "-e", "POSTGRES_PASSWORD=postgres", "-p", "127.0.0.1:${port}:5432", $PostgresImage) | Out-Null
    $containerCreated = $true
    $mainDetails = ((Invoke-DockerChecked @('inspect',$container,'--format','{{json .}}')) -join "`n") | ConvertFrom-Json
    if (@($mainDetails.Mounts).Count -ne 1 -or $mainDetails.Mounts[0].Type -ne 'bind' -or $mainDetails.Mounts[0].Destination -ne '/var/lib/postgresql' -or
        -not (Test-ExpectedBindSource ([string]$mainDetails.Mounts[0].Source) $storageRoot)) { throw 'Restore-safety PostgreSQL must use only its exact test-owned data bind mount.' }
    Wait-Postgres
    $version = ((Invoke-DockerChecked @("exec", $container, "postgres", "--version")) -join " ").Trim(); $results.postgresVersion = $version
    Invoke-Sql "create schema recovery_test; create table recovery_test.recovery_probe(id integer primary key); insert into recovery_test.recovery_probe values (1); create table recovery_test.tenant_probe(id integer primary key); alter table recovery_test.tenant_probe enable row level security; alter table recovery_test.tenant_probe force row level security; insert into recovery_test.tenant_probe values (1);" | Out-Null
    $env:TODIR_BACKUP_ENCRYPTION_KEY = $key
    & pwsh -NoProfile -File (Join-Path $scriptRoot "backup.ps1") -Container $container -Database postgres -OutputPath $backupPath -RequireEncryption 2>&1 | Out-Host
    if ($LASTEXITCODE -ne 0) { throw "Safety regression backup failed." }
    $manifest = Get-Content -Raw -LiteralPath "$backupPath.manifest.json" | ConvertFrom-Json
    $results.backupId = [string]$manifest.backupId; $results.checks.encryptedBackup = "PASS"

    if ($existingDatabase -notmatch '^recovery_verify_[a-f0-9]{32}$') { throw "The existing-database fixture name is not valid for restore verification." }
    Invoke-DockerChecked @("exec", $container, "createdb", "--username=postgres", $existingDatabase) | Out-Null; $existingCreated = $true
    Invoke-Sql -Database $existingDatabase "create table public.safety_marker(value text primary key); insert into public.safety_marker values ('protected');" | Out-Null
    if ((Invoke-Sql "select exists(select 1 from pg_database where datname='$existingDatabase');") -ne 't') { throw "Existing database fixture was not present before the restore attempt." }
    Invoke-ExpectedFailure (Join-Path $scriptRoot "restore-verify.ps1") @("-Container", $container, "-Database", "postgres", "-BackupPath", $backupPath, "-AllowDisposableRestore", "-RestoreDatabase", $existingDatabase) 'already exists; refusing to overwrite'
    if ((Invoke-Sql "select exists(select 1 from pg_database where datname='$existingDatabase');") -ne 't') { throw "Existing similarly named database disappeared." }
    if ((Invoke-Sql -Database $existingDatabase "select count(*) from public.safety_marker;") -ne '1') { throw "Existing database marker changed." }
    $results.checks.existingDatabaseProtected = "PASS"

    Invoke-ExpectedFailure (Join-Path $scriptRoot "restore-verify.ps1") @("-Container", $container, "-Database", "postgres", "-BackupPath", $backupPath, "-AllowDisposableRestore", "-RestoreDatabase", "postgres") 'RestoreDatabase must use the recovery_verify_<unique> safe name'
    $results.checks.protectedDatabaseRejected = "PASS"

    Invoke-DockerChecked @("run", "-d", "--rm", "--name", $unrecognized, "--label", "todir.recovery.test=$testId", "--mount", "type=bind,source=$unrecognizedStorage,target=/var/lib/postgresql", "-e", "POSTGRES_PASSWORD=postgres", $PostgresImage) | Out-Null; $unrecognizedCreated = $true
    $unrecognizedDetails = ((Invoke-DockerChecked @("inspect", $unrecognized, "--format", "{{json .}}")) -join "") | ConvertFrom-Json
    if (@($unrecognizedDetails.Mounts | Where-Object { $_.Type -eq 'volume' }).Count -ne 0 -or
        @($unrecognizedDetails.Mounts).Count -ne 1 -or $unrecognizedDetails.Mounts[0].Type -ne 'bind' -or
        $unrecognizedDetails.Mounts[0].Destination -ne '/var/lib/postgresql' -or -not (Test-ExpectedBindSource ([string]$unrecognizedDetails.Mounts[0].Source) $unrecognizedStorage)) {
        throw "The unrecognized-container fixture must use only its test-owned bind mount."
    }
    Invoke-ExpectedFailure (Join-Path $scriptRoot "restore-verify.ps1") @("-Container", $unrecognized, "-Database", "postgres", "-BackupPath", $backupPath, "-AllowDisposableRestore") 'Refusing restore verification unless'
    $results.checks.unrecognizedContainerRejected = "PASS"

    $tampered = Join-Path $storageRoot "tampered.dump"; Copy-Item -LiteralPath $backupPath -Destination $tampered
    $tamperedBytes = [IO.File]::ReadAllBytes($tampered); $tamperedBytes[($tamperedBytes.Length - 1)] = $tamperedBytes[($tamperedBytes.Length - 1)] -bxor 255; [IO.File]::WriteAllBytes($tampered, $tamperedBytes)
    Copy-Item -LiteralPath "$backupPath.manifest.json" -Destination "$tampered.manifest.json"
    Invoke-ExpectedFailure (Join-Path $scriptRoot "restore-verify.ps1") @("-Container", $container, "-Database", "postgres", "-BackupPath", $tampered, "-AllowDisposableRestore") 'checksum mismatch'
    $results.checks.checksumMismatchRejected = "PASS"

    & pwsh -NoProfile -File (Join-Path $scriptRoot "restore-verify.ps1") -Container $container -Database postgres -BackupPath $backupPath -AllowDisposableRestore -VerificationSchema recovery_test -VerificationTable recovery_probe 2>&1 | Out-Host
    if ($LASTEXITCODE -ne 0) { throw "A newly created disposable restore target did not complete." }
    if ((Invoke-Sql "select exists(select 1 from pg_database where datname like 'recovery_verify_%' and datname <> '$existingDatabase');") -ne 'f') { throw "A restore target created by this run was not cleaned." }
    $results.checks.createdTargetCleaned = "PASS"
    $results.status = "verified"
}
catch {
    $message = [string]$_.Exception.Message
    $message = $message -replace '(?i)(password|secret|token|credential|encryption key|backup key)[^\r\n;]*', '$1=[REDACTED]'
    $message = $message -replace '[A-Za-z0-9+/]{40,}={0,2}', '[REDACTED]'
    $results.failure = [ordered]@{ type = $_.Exception.GetType().FullName; message = $message }
    throw
}
finally {
    try {
    $results.durationSeconds = ([DateTimeOffset]::UtcNow - $started).TotalSeconds
    $results.finalAcceptance = if ($results.status -eq 'verified') { 'PASS' } else { 'FAIL' }
    if ($results.status -eq 'failed' -and $null -eq $results.failure) { $results.failure = [ordered]@{ type = 'Unknown'; message = 'Safety regression failed before a sanitized exception was captured.' } }
    if ($null -eq $previousKey) { Remove-Item Env:TODIR_BACKUP_ENCRYPTION_KEY -ErrorAction SilentlyContinue } else { $env:TODIR_BACKUP_ENCRYPTION_KEY = $previousKey }
    if ($unrecognizedCreated) { try { Stop-TestContainer $unrecognized $false $true } catch { $cleanupErrors.Add($_.Exception.Message) } }
    if ($existingCreated -and $containerCreated) { try { Invoke-DockerChecked @("exec", $container, "dropdb", "--username=postgres", $existingDatabase) | Out-Null } catch { } }
    if ($containerCreated) { try { Stop-TestContainer $container $true $true } catch { $cleanupErrors.Add($_.Exception.Message) } }
    if ($cleanupErrors.Count -eq 0) { try { Assert-TestStorageAbsent } catch { $cleanupErrors.Add($_.Exception.Message) } }
    if ($cleanupErrors.Count -eq 0 -and (Test-Path -LiteralPath $storageRoot)) {
        Assert-NoReparsePointInPath $storageRoot
        Assert-NoReparsePointInPath $storageOwner
        if ((Test-Path -LiteralPath $storageOwner -PathType Leaf) -and (Get-Content -Raw -LiteralPath $storageOwner) -eq $testId) {
            try { Remove-Item -LiteralPath $storageRoot -Recurse -Force; if (Test-Path -LiteralPath $storageRoot) { throw "Test-owned storage remains after cleanup: $storageRoot" } }
            catch { $cleanupErrors.Add($_.Exception.Message) }
        } else { $cleanupErrors.Add("Refusing to remove storage without its exact test-ID marker: $storageRoot") }
    } elseif ($cleanupErrors.Count -gt 0 -and (Test-Path -LiteralPath $storageRoot)) { $cleanupErrors.Add("Preserved restore-safety storage because container absence was not proven: $storageRoot") }
    if ((Test-Path -LiteralPath $evidence -PathType Container) -and (Test-Path -LiteralPath $ownerPath -PathType Leaf) -and (Get-Content -Raw -LiteralPath $ownerPath) -eq $testId) { $results | ConvertTo-Json -Depth 8 | Set-Content -LiteralPath (Join-Path $evidence "recovery-evidence.json") -Encoding UTF8 }
    if ($cleanupErrors.Count -gt 0) { throw "Restore-safety cleanup failed: $($cleanupErrors -join '; ')" }
    } finally {
        try { $testMutex.ReleaseMutex() } catch { }
        $testMutex.Dispose()
    }
}
