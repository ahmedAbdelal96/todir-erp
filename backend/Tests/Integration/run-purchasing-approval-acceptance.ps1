[CmdletBinding()]
param(
    [Parameter(Mandatory)] [ValidatePattern('^[a-z0-9][a-z0-9-]{2,47}$')] [string]$TestId,
    [Parameter(Mandatory)] [ValidateNotNullOrEmpty()] [string]$Filter,
    [ValidateSet('Development','Disposable')][string]$RuntimeMode = 'Development',
    [ValidateSet('fresh-install','historical-upgrade','destructive-recovery','release-verification')][string]$IsolationPurpose,
    [ValidateSet('Backend','Browser','Both')][string]$Stage = 'Backend',
    [string]$ResumeRunId,
    [switch]$BrowserAcceptance,
    [string]$BrowserSpec = 'tests/e2e/purchasing-approval-real-stack.spec.ts',
    [string]$BrowserFilter,
    [int]$BuildTimeoutSeconds = 600,
    [int]$TestTimeoutSeconds = 900,
    [string]$RabbitImage = 'rabbitmq:4-management'
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
if ($BrowserAcceptance -and $Stage -eq 'Backend') { $Stage = 'Both' }
if ($Stage -eq 'Both') { $BrowserAcceptance = $true }
if ($Stage -eq 'Browser' -and $RuntimeMode -ne 'Development') { throw 'A separate Browser stage uses the already-running Development services. Disposable release acceptance runs backend and browser together.' }
$repositoryRoot = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../..'))
$developmentSettingsPath = Join-Path $repositoryRoot 'backend/appsettings.Development.json'
$developmentSettings = $null
if ($RuntimeMode -eq 'Disposable' -and [string]::IsNullOrWhiteSpace($IsolationPurpose)) {
    throw 'Disposable mode requires an explicit release-level -IsolationPurpose.'
}
if ($RuntimeMode -eq 'Development' -and -not [string]::IsNullOrWhiteSpace($IsolationPurpose)) {
    throw '-IsolationPurpose is valid only with -RuntimeMode Disposable.'
}
if ($RuntimeMode -eq 'Development' -and $Filter -match 'PurchasingApprovalNotificationAndMyWorkCompleteRealVerticalJourney|PurchasingApprovalNotificationAcceptanceTests|EOE-P1-01 purchasing requisition flows') {
    throw 'The selected Purchasing approval scenario requires a clean database and an owned RabbitMQ container. Use an explicitly approved release-verification disposable run.'
}
$artifactRoot = Join-Path $repositoryRoot "artifacts/test-results/eoe-p101/$TestId"
$runId = if ([string]::IsNullOrWhiteSpace($ResumeRunId)) { [DateTimeOffset]::UtcNow.ToString('yyyyMMddTHHmmssfffZ') + '-' + [Guid]::NewGuid().ToString('N').Substring(0,8) } else { $ResumeRunId }
if ($runId -notmatch '^[A-Za-z0-9-]{8,80}$') { throw 'ResumeRunId contains unsupported characters.' }
$runDirectory = Join-Path $artifactRoot $runId
if (-not [string]::IsNullOrWhiteSpace($ResumeRunId)) {
    if (-not (Test-Path -LiteralPath $runDirectory -PathType Container)) { throw 'ResumeRunId does not identify an existing acceptance run.' }
    $priorStatusPath = Join-Path $runDirectory 'result.json'
    $priorHistoryPath = Join-Path $runDirectory 'history.jsonl'
    if (-not (Test-Path -LiteralPath $priorStatusPath -PathType Leaf) -or -not (Test-Path -LiteralPath $priorHistoryPath -PathType Leaf)) {
        throw 'Resume state is incomplete; result and attempt history are required before provisioning.'
    }
    try { $priorResume = Get-Content -Raw -LiteralPath $priorStatusPath | ConvertFrom-Json -ErrorAction Stop }
    catch { throw 'Resume result metadata is unreadable; refusing to provision resources.' }
    if ($priorResume.runId -ne $runId -or $priorResume.testId -ne $TestId -or $priorResume.filter -ne $Filter -or
        $priorResume.runtimeMode -ne $RuntimeMode -or $priorResume.isolationPurpose -ne $IsolationPurpose) {
        throw 'Resume metadata does not match the saved run, test ID, scenario, and runtime profile.'
    }
    $validHistoryEntry = $false
    foreach ($historyLine in (Get-Content -LiteralPath $priorHistoryPath)) {
        if ([string]::IsNullOrWhiteSpace($historyLine)) { continue }
        try {
            $historyEntry = $historyLine | ConvertFrom-Json -ErrorAction Stop
            if ($historyEntry.runId -eq $runId -and $historyEntry.testId -eq $TestId -and
                $historyEntry.filter -eq $Filter -and -not [string]::IsNullOrWhiteSpace($historyEntry.attemptId)) {
                $validHistoryEntry = $true
                break
            }
        } catch { }
    }
    if (-not $validHistoryEntry) { throw 'Resume attempt history is unreadable or does not belong to this run.' }
}
$null = New-Item -ItemType Directory -Path $runDirectory -Force
$attemptId = [DateTimeOffset]::UtcNow.ToString('yyyyMMddTHHmmssfffZ') + '-' + [Guid]::NewGuid().ToString('N').Substring(0,8)
$attemptStartedAt = [DateTimeOffset]::UtcNow.ToString('O')
$attemptDirectory = Join-Path $runDirectory "attempts/$attemptId"
$null = New-Item -ItemType Directory -Path $attemptDirectory -Force
$ledgerPath = Join-Path $artifactRoot 'acceptance-ledger.json'
$historyPath = Join-Path $runDirectory 'history.jsonl'
$rabbitName = "accept-rabbit-$TestId"
$rabbitUser = 'eoe_accept'
$rabbitVhost = '/erp-dev'
$rabbitPassword = [Convert]::ToBase64String([Security.Cryptography.RandomNumberGenerator]::GetBytes(32)).TrimEnd('=').Replace('+','a').Replace('/','b')
$rabbitCookie = [Convert]::ToHexString([Security.Cryptography.RandomNumberGenerator]::GetBytes(24)).ToLowerInvariant()
$rabbitOwned = $false
$disposableRunner = Join-Path $repositoryRoot 'backend/DbMigrator/Database/disposable-postgres-acceptance.ps1'
$testProject = Join-Path $repositoryRoot 'backend/Tests/Integration/IntegrationTests.csproj'
$browserRunner = Join-Path $repositoryRoot 'backend/Tests/Integration/run-purchasing-approval-browser-acceptance.ps1'
$buildOut = Join-Path $attemptDirectory 'build.stdout.log'
$buildErr = Join-Path $attemptDirectory 'build.stderr.log'
$testOut = Join-Path $attemptDirectory 'test.stdout.log'
$testErr = Join-Path $attemptDirectory 'test.stderr.log'
$testResultPath = Join-Path $attemptDirectory 'test-result.json'
$rabbitLog = Join-Path $attemptDirectory 'rabbitmq.log'
$transcriptPath = Join-Path $attemptDirectory 'runner-transcript.log'
$statusPath = Join-Path $runDirectory 'result.json'
$environmentKeys = @('TODIR_DATABASE_CONNECTION','DOTNET_ENVIRONMENT','ASPNETCORE_ENVIRONMENT','TODIR_RABBITMQ_HOST','TODIR_RABBITMQ_PORT','TODIR_RABBITMQ_USER','TODIR_RABBITMQ_PASSWORD','TODIR_RABBITMQ_VHOST','TODIR_RABBITMQ_CONSUMER','TODIR_RABBITMQ_CONTAINER','TODIR_ACCEPTANCE_TEST_ID','TODIR_REPOSITORY_ROOT','TODIR_CRM_TEST_DATABASE','TODIR_REDIS_ENABLED','TODIR_PERFORMANCE_SQL_COUNT','TODIR_EOE_BROWSER_CONTEXT_PATH','TODIR_EOE_BROWSER_ARTIFACTS','TODIR_CORS_ORIGINS','TODIR_ACCEPTANCE_API_URL','TODIR_ACCEPTANCE_WEB_URL')
$previousEnvironment = @{}
foreach ($key in $environmentKeys) { $previousEnvironment[$key] = [Environment]::GetEnvironmentVariable($key, 'Process') }
$runSucceeded = $false
$script:buildCacheHit = $false
$script:buildSeconds = $null
$script:testSeconds = $null
$script:preflightSeconds = $null
$script:elapsedSeconds = $null
$script:requestedStage = $Stage
$script:stageStartedAt = $attemptStartedAt
$script:lastCommand = ''
$script:databaseProvisionCount = 0
$script:containerProvisionCount = 0
$script:cleanupVerified = ($RuntimeMode -eq 'Development')
$preflightClock = $null
$mutexHash = [Convert]::ToHexString([Security.Cryptography.SHA256]::HashData([Text.Encoding]::UTF8.GetBytes($TestId)))
$testMutex = [Threading.Mutex]::new($false, "Global\TodirP1Acceptance-$mutexHash")
try { if (-not $testMutex.WaitOne(0)) { throw "An acceptance run already owns test ID $TestId." } }
catch [Threading.AbandonedMutexException] { }

function Save-Result([string]$State, [int]$ExitCode, [string]$Stage, [string]$Message = '') {
    if ($State -eq 'RUNNING') { $script:stageStartedAt = [DateTimeOffset]::UtcNow.ToString('O') }
    $prefix = if ($Stage -eq 'build') {'build'} else {'test'}
    $completedAt = if ($State -eq 'RUNNING') { $null } else { [DateTimeOffset]::UtcNow.ToString('O') }
    $record = [ordered]@{ runId=$runId; attemptId=$attemptId; attemptStartedAt=$attemptStartedAt; stageStartedAt=$script:stageStartedAt; stageCompletedAt=$completedAt; command=$script:lastCommand; testId=$TestId; filter=$Filter; runtimeMode=$RuntimeMode; isolationPurpose=$IsolationPurpose; requestedStage=$script:requestedStage; buildCacheHit=$script:buildCacheHit; preflightSeconds=$script:preflightSeconds; buildSeconds=$script:buildSeconds; testSeconds=$script:testSeconds; elapsedSeconds=$script:elapsedSeconds; databaseProvisionCount=$script:databaseProvisionCount; containerProvisionCount=$script:containerProvisionCount; cleanupVerified=$script:cleanupVerified; state=$State; testState=$script:testState; stage=$Stage; exitCode=$ExitCode; message=$Message; updatedAt=[DateTimeOffset]::UtcNow.ToString('O'); stdout="attempts/$attemptId/$prefix.stdout.log"; stderr="attempts/$attemptId/$prefix.stderr.log" }
    $json = $record | ConvertTo-Json -Depth 5
    $temporary = "$statusPath.tmp"
    [IO.File]::WriteAllText($temporary, $json, [Text.UTF8Encoding]::new($false))
    Move-Item -LiteralPath $temporary -Destination $statusPath -Force
    [IO.File]::AppendAllText($historyPath, ($record | ConvertTo-Json -Compress -Depth 5) + [Environment]::NewLine, [Text.UTF8Encoding]::new($false))
    $ledger = @()
    if (Test-Path -LiteralPath $ledgerPath) { $ledger = @(Get-Content -Raw -LiteralPath $ledgerPath | ConvertFrom-Json) }
    $ledger = @($ledger | Where-Object { -not $_.PSObject.Properties['attemptId'] -or $_.attemptId -ne $attemptId }) + @($record)
    $ledgerTemporary = "$ledgerPath.tmp"
    [IO.File]::WriteAllText($ledgerTemporary, ($ledger | ConvertTo-Json -Depth 5), [Text.UTF8Encoding]::new($false))
    Move-Item -LiteralPath $ledgerTemporary -Destination $ledgerPath -Force
}

function Invoke-Captured([string]$File, [string[]]$Arguments, [int]$TimeoutSeconds, [string]$Stdout, [string]$Stderr) {
    $quoted = foreach ($argument in $Arguments) {
        $builder = [Text.StringBuilder]::new()
        $null = $builder.Append('"')
        $slashes = 0
        foreach ($character in $argument.ToCharArray()) {
            if ($character -eq '\') { $slashes++; continue }
            if ($character -eq '"') {
                $null = $builder.Append('\', (2 * $slashes) + 1).Append('"')
                $slashes = 0
                continue
            }
            if ($slashes -gt 0) { $null = $builder.Append('\', $slashes); $slashes = 0 }
            $null = $builder.Append($character)
        }
        if ($slashes -gt 0) { $null = $builder.Append('\', 2 * $slashes) }
        $null = $builder.Append('"')
        $builder.ToString()
    }
    $process = Start-Process -FilePath $File -ArgumentList ($quoted -join ' ') -WorkingDirectory $repositoryRoot `
        -PassThru -NoNewWindow -RedirectStandardOutput $Stdout -RedirectStandardError $Stderr
    if (-not $process.WaitForExit($TimeoutSeconds * 1000)) {
        try { $process.Kill($true) } catch { }
        if (-not $process.WaitForExit(10000)) { return 125 }
        return 124
    }
    return $process.ExitCode
}

function Quote-WindowsArgument([string]$Argument) {
    $builder = [Text.StringBuilder]::new()
    $null = $builder.Append('"')
    $slashes = 0
    foreach ($character in $Argument.ToCharArray()) {
        if ($character -eq '\') { $slashes++; continue }
        if ($character -eq '"') { $null = $builder.Append('\', (2 * $slashes) + 1).Append('"'); $slashes = 0; continue }
        if ($slashes -gt 0) { $null = $builder.Append('\', $slashes); $slashes = 0 }
        $null = $builder.Append($character)
    }
    if ($slashes -gt 0) { $null = $builder.Append('\', 2 * $slashes) }
    $null = $builder.Append('"')
    return $builder.ToString()
}

function Test-TcpReady([string]$HostName, [int]$Port, [int]$TimeoutSeconds) {
    $deadline = [DateTimeOffset]::UtcNow.AddSeconds($TimeoutSeconds)
    do {
        $client = [Net.Sockets.TcpClient]::new()
        try {
            $connect = $client.ConnectAsync($HostName, $Port)
            if ($connect.Wait(700) -and $connect.Status -eq [Threading.Tasks.TaskStatus]::RanToCompletion -and $client.Connected) { return $true }
        } catch { } finally { $client.Dispose() }
        Start-Sleep -Milliseconds 250
    } while ([DateTimeOffset]::UtcNow -lt $deadline)
    return $false
}

function Assert-DevelopmentTargets {
    $script:developmentSettings = Get-Content -Raw -LiteralPath $developmentSettingsPath | ConvertFrom-Json
    if ([string]::IsNullOrWhiteSpace($env:DOTNET_ENVIRONMENT)) { $env:DOTNET_ENVIRONMENT = 'Development' }
    if ($env:DOTNET_ENVIRONMENT -ne 'Development') { throw 'Canonical acceptance requires DOTNET_ENVIRONMENT=Development.' }
    if ([string]::IsNullOrWhiteSpace($env:ASPNETCORE_ENVIRONMENT)) { $env:ASPNETCORE_ENVIRONMENT = 'Development' }
    if ($env:ASPNETCORE_ENVIRONMENT -ne 'Development') { throw 'Canonical acceptance requires ASPNETCORE_ENVIRONMENT=Development when it is configured.' }
    if ([string]::IsNullOrWhiteSpace($env:TODIR_DATABASE_CONNECTION)) { $env:TODIR_DATABASE_CONNECTION = [string]$script:developmentSettings.ConnectionStrings.Todir }
    $runtimeParts = Get-ConnectionParts $env:TODIR_DATABASE_CONNECTION
    $canonicalParts = Get-ConnectionParts ([string]$script:developmentSettings.ConnectionStrings.Todir)
    $runtimeHost = $runtimeParts['host']; if (-not $runtimeHost) { $runtimeHost = $runtimeParts['server'] }
    $canonicalHost = $canonicalParts['host']; if (-not $canonicalHost) { $canonicalHost = $canonicalParts['server'] }
    $runtimeDb = $runtimeParts['database']; if (-not $runtimeDb) { $runtimeDb = $runtimeParts['initial catalog'] }
    $canonicalDb = $canonicalParts['database']; if (-not $canonicalDb) { $canonicalDb = $canonicalParts['initial catalog'] }
    $runtimePort = $runtimeParts['port']; if (-not $runtimePort) { $runtimePort = '5432' }
    $canonicalPort = $canonicalParts['port']; if (-not $canonicalPort) { $canonicalPort = '5432' }
    $runtimeUser = $runtimeParts['username']; if (-not $runtimeUser) { $runtimeUser = $runtimeParts['user id'] }
    $canonicalUser = $canonicalParts['username']; if (-not $canonicalUser) { $canonicalUser = $canonicalParts['user id'] }
    if ($runtimeHost -notin @('localhost','127.0.0.1','::1') -or $runtimeHost -ne $canonicalHost -or $runtimePort -ne $canonicalPort -or $runtimeDb -ne $canonicalDb -or $runtimeUser -ne $canonicalUser) {
        throw 'Configured connection does not match the canonical local Development database target.'
    }
    if (-not (Test-TcpReady $runtimeHost ([int]$runtimePort) 2)) { throw "Canonical Development PostgreSQL is unavailable at $runtimeHost`:$runtimePort. No database or container was created." }
    foreach ($key in @('TODIR_RABBITMQ_HOST','TODIR_RABBITMQ_PORT','TODIR_RABBITMQ_USER','TODIR_RABBITMQ_PASSWORD','TODIR_RABBITMQ_VHOST','TODIR_RABBITMQ_CONSUMER')) {
        if ([string]::IsNullOrWhiteSpace([Environment]::GetEnvironmentVariable($key,'Process')) -and -not [string]::IsNullOrWhiteSpace([string]$script:developmentSettings.$key)) { [Environment]::SetEnvironmentVariable($key,[string]$script:developmentSettings.$key,'Process') }
    }
    $brokerHost = if ($env:TODIR_RABBITMQ_HOST) { $env:TODIR_RABBITMQ_HOST } else { 'localhost' }
    $brokerPort = if ($env:TODIR_RABBITMQ_PORT) { [int]$env:TODIR_RABBITMQ_PORT } else { 5672 }
    $requiresRabbitMq = $Filter -match '(?i)rabbit|worker|notification|inbox|outbox|consumer|broker|messaging'
    if ($requiresRabbitMq -and -not (Test-TcpReady $brokerHost $brokerPort 2)) { throw "Selected backend scenario requires configured Development RabbitMQ at $brokerHost`:$brokerPort. No broker was created." }
}

function Remove-OwnedRabbit {
    $detailsJson = @(& docker inspect $rabbitName --format '{{json .}}' 2>&1)
    if ($LASTEXITCODE -ne 0) {
        if (($detailsJson -join ' ') -match '(?i)no such (object|container)') { return }
        throw 'Cannot prove prior RabbitMQ acceptance container absence.'
    }
    $details = ($detailsJson -join "`n") | ConvertFrom-Json
    if ($details.Name -ne "/$rabbitName" -or $details.Config.Labels.'todir.acceptance.test' -ne $TestId -or
        $details.Config.Labels.'todir.acceptance.disposable' -ne 'true' -or $details.Config.Image -ne $RabbitImage) {
        throw "Refusing to remove an unowned RabbitMQ container named $rabbitName."
    }
    $mounts = @($details.Mounts)
    if ($mounts.Count -ne 0) { throw 'Refusing to remove a RabbitMQ acceptance container with unexpected persistent mounts.' }
    & docker rm -f $rabbitName *> $null
    if ($LASTEXITCODE -ne 0) { throw 'Could not remove the owned RabbitMQ acceptance container.' }
    $after = @(& docker inspect $rabbitName --format '{{json .}}' 2>&1)
    if ($LASTEXITCODE -eq 0 -or ($after -join ' ') -notmatch '(?i)no such (object|container)') { throw 'Owned RabbitMQ absence could not be verified after cleanup.' }
}

function Get-SourceFingerprint {
    $hash = [Security.Cryptography.IncrementalHash]::CreateHash([Security.Cryptography.HashAlgorithmName]::SHA256)
    try {
        $trackedPaths = @(& git -C $repositoryRoot ls-files --cached --others --exclude-standard -- backend)
        if ($LASTEXITCODE -ne 0) { throw 'Cannot enumerate source inputs for build validation.' }
        # Acceptance orchestration scripts do not affect the compiled assembly and must not invalidate build reuse.
        $paths = @($trackedPaths | Where-Object { [IO.Path]::GetExtension($_) -in @('.cs','.csproj','.props','.targets','.json','.resx','.config','.sql','.yaml','.yml') } |
            ForEach-Object { Join-Path $repositoryRoot $_ })
        $rootBuildInputs = @(Get-ChildItem -LiteralPath $repositoryRoot -File | Where-Object { $_.Name -match '^(Directory\..+\.(props|targets)|global\.json|NuGet\.Config|[^/]+\.sln)$' } | ForEach-Object { $_.FullName })
        $paths += $rootBuildInputs
        $sortedPaths = @($paths | Sort-Object -Unique)
        $relativePaths = @($sortedPaths | ForEach-Object { [IO.Path]::GetRelativePath($repositoryRoot, $_).Replace('\','/') })
        $blobHashes = @($relativePaths | & git -C $repositoryRoot hash-object --stdin-paths)
        if ($LASTEXITCODE -ne 0 -or $blobHashes.Count -ne $relativePaths.Count) { throw 'Cannot hash all backend build inputs.' }
        for ($index=0; $index -lt $relativePaths.Count; $index++) {
            $hash.AppendData([Text.Encoding]::UTF8.GetBytes($relativePaths[$index] + "`n" + $blobHashes[$index] + "`n"))
        }
        return [Convert]::ToHexString($hash.GetHashAndReset()).ToLowerInvariant()
    } finally { $hash.Dispose() }
}

function Get-ConnectionParts([string]$Connection) {
    $parts = @{}
    foreach ($part in ($Connection -split ';')) {
        if ($part -match '^\s*(?<key>[^=]+)\s*=\s*(?<value>.*)\s*$') { $parts[$Matches.key.Trim().ToLowerInvariant()] = $Matches.value.Trim() }
    }
    return $parts
}

try {
    Start-Transcript -LiteralPath $transcriptPath -Force | Out-Null
    $script:testState = 'NOT RUN'
    $preflightClock=[Diagnostics.Stopwatch]::StartNew()
    if (-not [string]::IsNullOrWhiteSpace($ResumeRunId) -and (Test-Path -LiteralPath $statusPath)) {
        $prior = Get-Content -Raw -LiteralPath $statusPath | ConvertFrom-Json
        if ($prior.runId -ne $runId -or $prior.testId -ne $TestId -or $prior.filter -ne $Filter -or
            $prior.runtimeMode -ne $RuntimeMode -or $prior.isolationPurpose -ne $IsolationPurpose) { throw 'Resume metadata does not match the saved run, scenario, and runtime profile.' }
    }
    if ($RuntimeMode -eq 'Development') { Assert-DevelopmentTargets }
    if ($RuntimeMode -eq 'Disposable') {
        $null = & docker info 2>&1
        if ($LASTEXITCODE -ne 0) { throw 'Docker Engine is unavailable for the explicitly requested isolated verification.' }
    }
    if ($BrowserAcceptance -and $RuntimeMode -eq 'Development' -and ([string]::IsNullOrWhiteSpace($env:TODIR_ACCEPTANCE_API_URL) -or [string]::IsNullOrWhiteSpace($env:TODIR_ACCEPTANCE_WEB_URL))) {
        throw 'Development browser acceptance requires explicit local TODIR_ACCEPTANCE_API_URL and TODIR_ACCEPTANCE_WEB_URL values.'
    }
    $preflightClock.Stop()
    $script:preflightSeconds=[Math]::Round($preflightClock.Elapsed.TotalSeconds,3)
    $runClock = [Diagnostics.Stopwatch]::StartNew()
    if ($Stage -eq 'Browser') {
        if ([string]::IsNullOrWhiteSpace($ResumeRunId)) { throw 'Browser-only execution requires -ResumeRunId from a completed backend stage.' }
        if ([string]::IsNullOrWhiteSpace($env:TODIR_ACCEPTANCE_API_URL) -or [string]::IsNullOrWhiteSpace($env:TODIR_ACCEPTANCE_WEB_URL)) { throw 'Browser-only Development execution requires explicit local API and web URLs.' }
        $previousAttempts = @(Get-ChildItem -LiteralPath (Join-Path $runDirectory 'attempts') -Directory | Sort-Object LastWriteTimeUtc -Descending)
        $backendAttempt = $null
        foreach ($candidate in $previousAttempts) {
            $candidateResultPath = Join-Path $candidate.FullName 'test-result.json'
            if (Test-Path -LiteralPath $candidateResultPath) {
                $candidateResult = Get-Content -Raw -LiteralPath $candidateResultPath | ConvertFrom-Json
                if ($candidateResult.state -in @('PASSED','PASSED_WITH_BROWSER') -and $candidateResult.filter -eq $Filter) { $backendAttempt = $candidate; break }
            }
        }
        if ($null -eq $backendAttempt) { throw 'No successful compatible backend attempt exists in this run.' }
        $requiresPurchasingContext = [IO.Path]::GetFileName($BrowserSpec) -eq 'purchasing-approval-real-stack.spec.ts'
        $savedContext = Join-Path $backendAttempt.FullName 'browser-context.json'
        if ($requiresPurchasingContext -and -not (Test-Path -LiteralPath $savedContext -PathType Leaf)) { throw 'The selected Purchasing browser journey requires its matching backend recovery context.' }
        if (Test-Path -LiteralPath $savedContext -PathType Leaf) {
            Copy-Item -LiteralPath $savedContext -Destination (Join-Path $attemptDirectory 'browser-context.json')
            $env:TODIR_EOE_BROWSER_CONTEXT_PATH = Join-Path $attemptDirectory 'browser-context.json'
        } else { $env:TODIR_EOE_BROWSER_CONTEXT_PATH = '' }
        $env:TODIR_EOE_BROWSER_ARTIFACTS = Join-Path $attemptDirectory 'browser'
        $null = New-Item -ItemType Directory -Path $env:TODIR_EOE_BROWSER_ARTIFACTS -Force
        $env:TODIR_REPOSITORY_ROOT = $repositoryRoot
        $browserStarted = [DateTimeOffset]::UtcNow.ToString('O')
        $script:lastCommand = "Playwright $BrowserSpec against configured Development services"
        Save-Result 'RUNNING' -1 'browser'
        & $browserRunner -ArtifactDirectory $env:TODIR_EOE_BROWSER_ARTIFACTS -PlaywrightSpec $BrowserSpec -PlaywrightGrep $BrowserFilter -UseExistingDevelopmentServices -ApiAddress $env:TODIR_ACCEPTANCE_API_URL -WebAddress $env:TODIR_ACCEPTANCE_WEB_URL
        $browserStageSucceeded = $?
        if (-not $browserStageSucceeded) { throw 'Browser-only acceptance failed. Inspect the saved browser result and Playwright logs.' }
        $browserResult = [ordered]@{ runId=$runId; attemptId=$attemptId; testId=$TestId; filter=$Filter; runtimeMode='Development'; stage='Browser'; state='PASSED_BROWSER'; startedAt=$browserStarted; completedAt=[DateTimeOffset]::UtcNow.ToString('O'); reusedBackendAttempt=$backendAttempt.Name; browserEvidence='browser/browser-result.json' }
        [IO.File]::WriteAllText($testResultPath, ($browserResult | ConvertTo-Json -Depth 5), [Text.UTF8Encoding]::new($false))
        $script:testState = 'PASSED_BROWSER'
        $script:elapsedSeconds = [Math]::Round($runClock.Elapsed.TotalSeconds,3)
        Save-Result 'PASSED_BROWSER' 0 'browser'
        $runSucceeded = $true
        $runClock.Stop()
        Write-Output "Browser stage passed against configured Development services. Reused backend attempt $($backendAttempt.Name). Evidence: $runDirectory"
    } else {
    $buildClock = [Diagnostics.Stopwatch]::StartNew()
    $script:lastCommand = 'dotnet build backend/Tests/Integration/IntegrationTests.csproj -c Release -p:DisableApiPortCleanup=true --no-restore'
    Save-Result 'RUNNING' -1 'build'
    $sourceFingerprint = Get-SourceFingerprint
    $buildManifestPath = Join-Path $artifactRoot 'integration-build.json'
    $integrationAssembly = Join-Path $repositoryRoot 'backend/Tests/Integration/bin/Release/net10.0/IntegrationTests.dll'
    $cachedBuild = $false
    if (Test-Path -LiteralPath $buildManifestPath -PathType Leaf) {
        try { $buildManifest = Get-Content -Raw -LiteralPath $buildManifestPath | ConvertFrom-Json; $cachedBuild = ($buildManifest.sourceFingerprint -eq $sourceFingerprint -and (Test-Path -LiteralPath $integrationAssembly -PathType Leaf)) } catch { $cachedBuild = $false }
    }
    if ($cachedBuild) {
        [IO.File]::WriteAllText($buildOut, 'Skipped build because the source fingerprint matches the validated output.' + [Environment]::NewLine, [Text.UTF8Encoding]::new($false))
        [IO.File]::WriteAllText($buildErr, '', [Text.UTF8Encoding]::new($false))
    } else {
        $buildExit = Invoke-Captured 'dotnet' @('build',$testProject,'-c','Release','-p:DisableApiPortCleanup=true','--no-restore') $BuildTimeoutSeconds $buildOut $buildErr
        if ($buildExit -ne 0) { Save-Result 'FAILED' $buildExit 'build' 'Integration test build failed, timed out, or could not be terminated.'; throw "Build failed; inspect $runDirectory." }
        [IO.File]::WriteAllText($buildManifestPath, (@{ sourceFingerprint=$sourceFingerprint; assembly='backend/Tests/Integration/bin/Release/net10.0/IntegrationTests.dll'; builtAt=[DateTimeOffset]::UtcNow.ToString('O'); configuration='Release' } | ConvertTo-Json -Depth 4), [Text.UTF8Encoding]::new($false))
    }
    $buildClock.Stop()
    $script:buildCacheHit = $cachedBuild
    $script:buildSeconds = [Math]::Round($buildClock.Elapsed.TotalSeconds,3)
    Save-Result 'BUILD_PASSED' 0 'build' $(if($cachedBuild){'Source fingerprint matched the existing integration assembly.'}else{'Integration test build completed.'})
    if ($RuntimeMode -eq 'Disposable') {
        Remove-OwnedRabbit
        $dockerArgs = @('run','-d','--name',$rabbitName,'--label',"todir.acceptance.test=$TestId",'--label','todir.acceptance.disposable=true',
            '--user','999:999','--tmpfs','/var/lib/rabbitmq:rw,noexec,nosuid,size=256m,uid=999,gid=999',
            '-p','127.0.0.1::5672','-e',"RABBITMQ_DEFAULT_USER=$rabbitUser",'-e',"RABBITMQ_DEFAULT_PASS=$rabbitPassword",
            '-e',"RABBITMQ_DEFAULT_VHOST=$rabbitVhost",'-e',"RABBITMQ_ERLANG_COOKIE=$rabbitCookie",$RabbitImage)
        $rabbitOwned = $true
        $null = & docker @dockerArgs 2>&1
        if ($LASTEXITCODE -ne 0) { throw 'Could not start the isolated RabbitMQ acceptance container.' }
        $script:containerProvisionCount++
        $readyDeadline = [DateTimeOffset]::UtcNow.AddSeconds(90)
        $rabbitPort = 0
        $rabbitReady = $false
        do {
            $portText = @(& docker port $rabbitName '5672/tcp' 2>&1)
            $portValue = $portText -join ''
            if ($LASTEXITCODE -eq 0 -and $portValue -match '127\.0\.0\.1:(\d+)') { $rabbitPort = [int]$Matches[1] }
            if ($rabbitPort -gt 0 -and (Test-TcpReady '127.0.0.1' $rabbitPort 2)) {
                $ping = @(& docker exec $rabbitName rabbitmq-diagnostics -q ping 2>&1)
                if ($LASTEXITCODE -eq 0) { $rabbitReady = $true; break }
            }
            Start-Sleep -Milliseconds 500
        } while ([DateTimeOffset]::UtcNow -lt $readyDeadline)
        if (-not $rabbitReady) { throw 'RabbitMQ readiness timed out after 90 seconds.' }
        $env:TODIR_RABBITMQ_HOST = '127.0.0.1'
        $env:TODIR_RABBITMQ_PORT = $rabbitPort.ToString([Globalization.CultureInfo]::InvariantCulture)
        $env:TODIR_RABBITMQ_USER = $rabbitUser
        $env:TODIR_RABBITMQ_PASSWORD = $rabbitPassword
        $env:TODIR_RABBITMQ_VHOST = $rabbitVhost
        $env:TODIR_RABBITMQ_CONSUMER = 'true'
        $env:TODIR_RABBITMQ_CONTAINER = $rabbitName
    } else {
        $env:TODIR_RABBITMQ_CONTAINER = ''
    }
    $env:TODIR_ACCEPTANCE_TEST_ID = $TestId
    $env:TODIR_REPOSITORY_ROOT = $repositoryRoot
    if ($BrowserAcceptance) {
        $env:TODIR_EOE_BROWSER_CONTEXT_PATH = Join-Path $attemptDirectory 'browser-context.json'
        $env:TODIR_EOE_BROWSER_ARTIFACTS = Join-Path $attemptDirectory 'browser'
        $null = New-Item -ItemType Directory -Path $env:TODIR_EOE_BROWSER_ARTIFACTS -Force
    }
    $env:TODIR_PERFORMANCE_SQL_COUNT = 'true'

    $testArguments = @('test',$testProject,'-c','Release','--no-build','--no-restore','--filter',$Filter,'--logger','console;verbosity=normal')
    $testArgumentLine = (@($testArguments | ForEach-Object { Quote-WindowsArgument $_ }) -join ' ')
    $script:lastCommand = "dotnet test backend/Tests/Integration/IntegrationTests.csproj -c Release --no-build --no-restore --filter `"$Filter`""
    Save-Result 'RUNNING' -1 'postgres-and-test'
    $acceptance = {
        $env:TODIR_CRM_TEST_DATABASE = '1'
        $testStartedAt = [DateTimeOffset]::UtcNow.ToString('O')
        $testClock = [Diagnostics.Stopwatch]::StartNew()
        $process = Start-Process -FilePath 'dotnet' -ArgumentList $testArgumentLine -WorkingDirectory $repositoryRoot -PassThru -NoNewWindow -RedirectStandardOutput $testOut -RedirectStandardError $testErr
        $testExit = if ($process.WaitForExit($TestTimeoutSeconds * 1000)) { $process.ExitCode } else {
            try { $process.Kill($true) } catch { }
            if ($process.WaitForExit(10000)) { 124 } else { 125 }
        }
        $testState = if ($testExit -eq 0) {'PASSED'} else {'FAILED'}
        $testClock.Stop()
        $testResult = [ordered]@{ runId=$runId; attemptId=$attemptId; testId=$TestId; filter=$Filter; runtimeMode=$RuntimeMode; isolationPurpose=$IsolationPurpose; state=$testState; exitCode=$testExit; elapsedSeconds=[Math]::Round($testClock.Elapsed.TotalSeconds,3); startedAt=$testStartedAt; completedAt=[DateTimeOffset]::UtcNow.ToString('O'); stdout="attempts/$attemptId/test.stdout.log"; stderr="attempts/$attemptId/test.stderr.log" }
        [IO.File]::WriteAllText($testResultPath, ($testResult | ConvertTo-Json -Depth 5), [Text.UTF8Encoding]::new($false))
        if ($testExit -ne 0) { throw "Acceptance test exited $testExit; inspect $runDirectory." }
        if ($BrowserAcceptance) {
            if ($RuntimeMode -eq 'Development') {
                & $browserRunner -ArtifactDirectory $env:TODIR_EOE_BROWSER_ARTIFACTS -PlaywrightSpec $BrowserSpec -PlaywrightGrep $BrowserFilter -UseExistingDevelopmentServices -ApiAddress $env:TODIR_ACCEPTANCE_API_URL -WebAddress $env:TODIR_ACCEPTANCE_WEB_URL
            } else {
                & $browserRunner -ArtifactDirectory $env:TODIR_EOE_BROWSER_ARTIFACTS -PlaywrightSpec $BrowserSpec
            }
            $browserStageSucceeded = $?
            if (-not $browserStageSucceeded) { throw "Browser acceptance failed; inspect $env:TODIR_EOE_BROWSER_ARTIFACTS." }
            $testResult.state = 'PASSED_WITH_BROWSER'
            $testResult.completedAt = [DateTimeOffset]::UtcNow.ToString('O')
            $testResult.browserEvidence = 'browser/browser-result.json'
            [IO.File]::WriteAllText($testResultPath, ($testResult | ConvertTo-Json -Depth 5), [Text.UTF8Encoding]::new($false))
        }
    }.GetNewClosure()
    if ($RuntimeMode -eq 'Disposable') {
        $script:databaseProvisionCount = 1
        $script:containerProvisionCount++
        & $disposableRunner -TestId $TestId -SeedDevelopment -Acceptance $acceptance
        $script:cleanupVerified = $true
    } else {
        & $disposableRunner -UseExistingDevelopment -Acceptance $acceptance
    }
    $runClock.Stop()
    $script:elapsedSeconds = [Math]::Round($runClock.Elapsed.TotalSeconds,3)
    $script:testSeconds = if (Test-Path -LiteralPath $testResultPath) { (Get-Content -Raw -LiteralPath $testResultPath | ConvertFrom-Json).elapsedSeconds } else { $null }
    $testOutcome = Get-Content -Raw -LiteralPath $testResultPath | ConvertFrom-Json
    $script:testState = $testOutcome.state
    Save-Result "TEST_$script:testState" $testOutcome.exitCode 'test'
    if ($script:testState -notin @('PASSED','PASSED_WITH_BROWSER')) { throw 'Acceptance runner ended without a persisted passing API/Worker and browser result.' }
    Save-Result 'RUNNING' 0 'cleanup'
    $runSucceeded = $true
    Write-Output "Acceptance passed in $([Math]::Round($runClock.Elapsed.TotalSeconds,1)) seconds. Runtime mode: $RuntimeMode. Build cache reused: $cachedBuild. Evidence: $runDirectory"
    }
}
catch {
    if ($null -ne $preflightClock -and $preflightClock.IsRunning) { $preflightClock.Stop(); $script:preflightSeconds=[Math]::Round($preflightClock.Elapsed.TotalSeconds,3); $script:elapsedSeconds=$script:preflightSeconds }
    $previous = if (Test-Path -LiteralPath $statusPath) { Get-Content -Raw -LiteralPath $statusPath | ConvertFrom-Json } else { $null }
    $failureCode = 1
    $failureStage = 'orchestration'
    if (Test-Path -LiteralPath $testResultPath) {
        $testOutcome = Get-Content -Raw -LiteralPath $testResultPath | ConvertFrom-Json
        $script:testState = $testOutcome.state
        if ($testOutcome.exitCode -ne 0) { $failureCode = $testOutcome.exitCode; $failureStage = 'test' }
    } elseif ($null -ne $previous -and $previous.exitCode -notin @(-1,0)) { $failureCode = $previous.exitCode; $failureStage = $previous.stage }
    Save-Result 'FAILED' $failureCode $failureStage $_.Exception.Message
    throw
}
finally {
    try {
        if ($rabbitOwned) {
            $logs = @(& docker logs $rabbitName 2>&1)
            [IO.File]::WriteAllLines($rabbitLog, [string[]]$logs, [Text.UTF8Encoding]::new($false))
            Remove-OwnedRabbit
        }
        if ($runSucceeded) { Save-Result 'PASSED' 0 'complete' 'Selected test passed. Runtime and cleanup behavior are recorded for the chosen profile.' }
    }
    catch { $script:cleanupVerified = $false; Save-Result 'FAILED' 1 'cleanup' $_.Exception.Message; throw }
    finally {
        try { Stop-Transcript | Out-Null } catch { }
        foreach ($key in $environmentKeys) { [Environment]::SetEnvironmentVariable($key, $previousEnvironment[$key], 'Process') }
        try { $testMutex.ReleaseMutex() } catch { }
        $testMutex.Dispose()
    }
}
