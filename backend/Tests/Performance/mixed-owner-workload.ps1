[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$ApiBaseUrl,
    [Parameter(Mandatory)][string]$ScenarioManifestPath,
    [string]$Concurrency = '1,2,4',
    [ValidateRange(1, 20)][int]$RequestsPerReadOperation = 2,
    [ValidateRange(1, 300)][int]$DurationSeconds = 120,
    [Parameter(Mandatory)][string]$OutputPath
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot 'platform-performance-helpers.ps1')
. (Join-Path $PSScriptRoot '..\..\DbMigrator\Database\file-recovery-verification.helpers.ps1')

function Resolve-ScenarioPath {
    param([string]$Template, [Guid]$EntityId, [Guid]$RecordId = [Guid]::Empty)
    $path = $Template.Replace('{{legalEntityId}}', $EntityId.ToString('D'))
    if ($path.Contains('{{recordId}}')) {
        if ($RecordId -eq [Guid]::Empty) { throw 'A read-back or cleanup path requires a persisted owner record ID.' }
        $path = $path.Replace('{{recordId}}', $RecordId.ToString('D'))
    }
    if ($path -match '\{\{[^}]+\}\}') { throw 'Scenario path contains an unsupported placeholder.' }
    return $path
}

function Get-JsonPathValue {
    param([object]$Json, [string]$Path)
    $value = $Json
    foreach ($segment in $Path.Split('.')) {
        if ($null -eq $value -or $null -eq $value.PSObject.Properties[$segment]) { return $null }
        $value = $value.$segment
    }
    return $value
}

function Invoke-OwnerHttp {
    param($Session, [string]$Method, [string]$Path, [object]$Body = $null, [string]$IdempotencyKey = '')
    $headers = @{ 'X-CSRF-TOKEN' = $Session.CsrfToken }
    if (-not [string]::IsNullOrWhiteSpace($IdempotencyKey)) { $headers['Idempotency-Key'] = $IdempotencyKey }
    $request = @{ Uri = "$ApiBaseUrl$Path"; Method = $Method; Headers = $headers; WebSession = $Session.Web; UseBasicParsing = $true; SkipHttpErrorCheck = $true; TimeoutSec = $DurationSeconds }
    if ($null -ne $Body) { $request.Body = $Body | ConvertTo-Json -Compress -Depth 12; $request.ContentType = 'application/json' }
    $watch = [Diagnostics.Stopwatch]::StartNew()
    try {
        $response = Invoke-WebRequest @request
        $watch.Stop()
        [pscustomobject]@{ StatusCode = [int]$response.StatusCode; Content = [string]$response.Content; Milliseconds = [Math]::Round($watch.Elapsed.TotalMilliseconds, 2); Success = ([int]$response.StatusCode -ge 200 -and [int]$response.StatusCode -lt 300) }
    }
    catch {
        $watch.Stop()
        [pscustomobject]@{ StatusCode = 0; Content = ''; Milliseconds = [Math]::Round($watch.Elapsed.TotalMilliseconds, 2); Success = $false }
    }
}

function Invoke-ParallelReplay {
    param([string]$Path, [string]$Method, [string]$CookieHeader, [string]$CsrfToken, [string]$BodyJson, [string]$IdempotencyKey, [int]$Count, [int]$Level)
    1..$Count | ForEach-Object -Parallel {
        $watch = [Diagnostics.Stopwatch]::StartNew()
        $headers = @{ Cookie = $using:CookieHeader; 'X-CSRF-TOKEN' = $using:CsrfToken; 'Idempotency-Key' = $using:IdempotencyKey }
        try {
            $response = Invoke-WebRequest -Uri "$using:ApiBaseUrl$using:Path" -Method $using:Method -Headers $headers -Body $using:BodyJson -ContentType 'application/json' -UseBasicParsing -SkipHttpErrorCheck -TimeoutSec $using:DurationSeconds
            $watch.Stop()
            [pscustomobject]@{ StatusCode = [int]$response.StatusCode; Content = [string]$response.Content; Milliseconds = [Math]::Round($watch.Elapsed.TotalMilliseconds, 2); Success = ([int]$response.StatusCode -ge 200 -and [int]$response.StatusCode -lt 300) }
        }
        catch { $watch.Stop(); [pscustomobject]@{ StatusCode = 0; Content = ''; Milliseconds = [Math]::Round($watch.Elapsed.TotalMilliseconds, 2); Success = $false } }
    } -ThrottleLimit $Level
}

function New-AuthenticatedScenarioSession {
    param([object]$Identity)
    if ([string]$Identity.passwordEnvironmentVariable -notmatch '^TODIR_REL3_[A-Z0-9_]*PASSWORD$') { throw 'Scenario password variable must use the dedicated TODIR_REL3_*PASSWORD name.' }
    $password = [Environment]::GetEnvironmentVariable([string]$Identity.passwordEnvironmentVariable)
    if ([string]::IsNullOrWhiteSpace($password)) { throw "Password environment variable '$($Identity.passwordEnvironmentVariable)' is not available." }
    $web = [Microsoft.PowerShell.Commands.WebRequestSession]::new()
    $csrfResponse = Invoke-WebRequest "$ApiBaseUrl/api/v1/auth/csrf" -WebSession $web -UseBasicParsing -TimeoutSec $DurationSeconds
    $csrf = [string]($csrfResponse.Content | ConvertFrom-Json).token
    $loginBody = @{ email = [string]$Identity.email; password = $password } | ConvertTo-Json -Compress
    $login = Invoke-WebRequest "$ApiBaseUrl/api/v1/auth/login" -Method Post -WebSession $web -Headers @{ 'X-CSRF-TOKEN' = $csrf } -ContentType 'application/json' -Body $loginBody -UseBasicParsing -SkipHttpErrorCheck -TimeoutSec $DurationSeconds
    if ([int]$login.StatusCode -ne 200) { throw "Acceptance identity login failed with HTTP $([int]$login.StatusCode)." }
    $password = $null; $loginBody = $null
    $freshCsrf = Invoke-WebRequest "$ApiBaseUrl/api/v1/auth/csrf" -WebSession $web -UseBasicParsing -TimeoutSec $DurationSeconds
    $csrf = [string]($freshCsrf.Content | ConvertFrom-Json).token
    $context = Invoke-WebRequest "$ApiBaseUrl/api/v1/session/context" -WebSession $web -UseBasicParsing -TimeoutSec $DurationSeconds
    $contextJson = $context.Content | ConvertFrom-Json
    if ([string]$contextJson.tenantId -ne [string]$Identity.tenantId) { throw 'Authenticated identity tenant does not match the scenario fixture tenant.' }
    $actualEntities = @($contextJson.context.legalEntities | ForEach-Object { [string]$_.id })
    $configuredEntities = @($Identity.legalEntityIds | ForEach-Object { [string]$_ })
    if (@($configuredEntities | Where-Object { $_ -in $actualEntities }).Count -eq 0) { throw 'Authenticated identity does not have a scenario legal entity in session context.' }
    $cookie = @($web.Cookies.GetCookies([Uri]$ApiBaseUrl) | ForEach-Object { "$($_.Name)=$($_.Value)" }) -join '; '
    if ([string]::IsNullOrWhiteSpace($cookie)) { throw 'Authenticated acceptance session did not issue a cookie.' }
    [pscustomobject]@{ Web = $web; CsrfToken = $csrf; CookieHeader = $cookie; Identity = $Identity; LegalEntityIds = $actualEntities }
}

function Assert-ResourceHeadroom {
    $memory = Get-CimInstance Win32_PerfFormattedData_PerfOS_Memory
    $headroom = ($memory.CommitLimit - $memory.CommittedBytes) / 1GB
    try { $guard = Assert-MixedWorkloadResourceHeadroom -CommitHeadroomGiB $headroom } catch { throw "$($_.Exception.Message) Observed $([Math]::Round($headroom, 2)) GiB." }
    return [pscustomobject]@{ CommitHeadroomGiB = $guard.CommitHeadroomGiB; MinimumCommitHeadroomGiB = $guard.MinimumCommitHeadroomGiB; PhysicalFreeGiB = [Math]::Round((Get-CimInstance Win32_OperatingSystem).FreePhysicalMemory / 1MB, 2); CFreeGiB = [Math]::Round((Get-PSDrive C).Free / 1GB, 2); DFreeGiB = [Math]::Round((Get-PSDrive D).Free / 1GB, 2) }
}

$scenario = Get-Content -Raw -LiteralPath (Resolve-Path -LiteralPath $ScenarioManifestPath) | ConvertFrom-Json
if ([int]$scenario.schemaVersion -ne 1 -or [string]$scenario.target.environment -ne 'Staging') { throw 'The mixed workload requires a schemaVersion 1 Staging scenario manifest.' }
$origin = [Uri]$ApiBaseUrl
if ($origin.Scheme -ne 'https' -or $ApiBaseUrl.TrimEnd('/') -ne ([string]$scenario.target.apiOrigin).TrimEnd('/')) { throw 'API origin must exactly match the HTTPS staging origin in the scenario manifest.' }
$ApiBaseUrl = $ApiBaseUrl.TrimEnd('/')
if (@($scenario.identities).Count -lt 2) { throw 'At least two authenticated, fixture-scoped identities are required for isolation checks.' }
$identityByName = @{}
foreach ($identity in $scenario.identities) {
    if ([string]::IsNullOrWhiteSpace([string]$identity.name) -or [string]::IsNullOrWhiteSpace([string]$identity.passwordEnvironmentVariable)) { throw 'Each identity needs a name and password environment-variable name.' }
    if ($identityByName.ContainsKey([string]$identity.name)) { throw 'Duplicate scenario identity name.' }
    $identityByName[[string]$identity.name] = $identity
}
$requiredOwners = @('Sales', 'Purchasing', 'Inventory', 'Invoicing', 'Payments')
$operations = @(Assert-MixedOwnerOperationSet -Operations @($scenario.operations) -RequiredOwners $requiredOwners)
foreach ($operation in $operations) {
    if (-not $identityByName.ContainsKey([string]$operation.identity)) { throw "Operation '$($operation.name)' names an unknown authenticated identity." }
    $identity = $identityByName[[string]$operation.identity]
    if ([string]$operation.tenantId -ne [string]$identity.tenantId -or [string]$operation.legalEntityId -notin @($identity.legalEntityIds | ForEach-Object { [string]$_ })) { throw "Operation '$($operation.name)' scope does not belong to its authenticated fixture identity." }
}
[void](Assert-MixedIsolationProbeSet -Probes @($scenario.isolationProbes) -Identities @($scenario.identities))
$resourceSnapshot = Assert-ResourceHeadroom
$concurrencyLevels = @($Concurrency -split ',' | ForEach-Object { $value = 0; if (-not [int]::TryParse($_.Trim(), [ref]$value)) { throw 'Concurrency must be a comma-separated integer list.' }; $value })
[void](Assert-MixedWorkloadProfile -RequestsPerOperation $RequestsPerReadOperation -ConcurrencyLevels $concurrencyLevels -DurationSeconds $DurationSeconds -RequiredOwners $requiredOwners -ConfiguredOwners @($operations | ForEach-Object owner | Sort-Object -Unique) -HasReadOperations (@($operations | Where-Object kind -eq 'read').Count -gt 0) -HasWriteOperations (@($operations | Where-Object kind -eq 'write').Count -gt 0) -HasIdempotencyReplay (@($operations | Where-Object { $_.kind -eq 'write' -and $_.idempotencyReplay }).Count -gt 0) -HasPostRunReconciliation (@($operations | Where-Object { $_.kind -eq 'write' -and $_.readBackPath -and $_.cleanupPath }).Count -gt 0) -HasScopeIsolation $true)
$plan = @(New-MixedOwnerExecutionPlan -Operations $operations -ConcurrencyLevels $concurrencyLevels -ReadRequestsPerOperation $RequestsPerReadOperation)
$resolvedOutput = [IO.Path]::GetFullPath($OutputPath)
$artifactsRoot = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..\..\..\artifacts\performance')) + [IO.Path]::DirectorySeparatorChar
if (-not $resolvedOutput.StartsWith($artifactsRoot, [StringComparison]::OrdinalIgnoreCase)) { throw 'OutputPath must remain under artifacts/performance.' }
if (Test-Path -LiteralPath $resolvedOutput) { throw 'Refusing to overwrite prior performance evidence.' }
New-Item -ItemType Directory -Force -Path (Split-Path -Parent $resolvedOutput) | Out-Null

$sessions = @{}
$results = [Collections.Generic.List[object]]::new()
$createdWrites = [Collections.Generic.List[object]]::new()
$runId = [Guid]::NewGuid().ToString('N')
$startedAt = [DateTimeOffset]::UtcNow
$deadline = $startedAt.AddSeconds($DurationSeconds)
$failure = $null
try {
    foreach ($identity in $scenario.identities) { $sessions[[string]$identity.name] = New-AuthenticatedScenarioSession $identity }
    foreach ($operation in $operations) {
        if ([string]$operation.legalEntityId -notin $sessions[[string]$operation.identity].LegalEntityIds) { throw "Authenticated identity scope does not include '$($operation.legalEntityId)'." }
    }
    foreach ($level in $concurrencyLevels) {
        foreach ($operation in @($operations | Where-Object kind -eq 'read')) {
            if ([DateTimeOffset]::UtcNow -ge $deadline) { throw 'Mixed workload duration budget expired before read operations completed.' }
            $session = $sessions[[string]$operation.identity]
            $path = Resolve-ScenarioPath -Template ([string]$operation.path) -EntityId ([Guid]$operation.legalEntityId)
            $requests = 1..$RequestsPerReadOperation | ForEach-Object { [pscustomobject]@{ Path = $path; TenantId = [string]$operation.tenantId; LegalEntityId = [string]$operation.legalEntityId; Owner = [string]$operation.owner; Operation = [string]$operation.name; Cookie = $session.CookieHeader; Csrf = $session.CsrfToken } }
            $readResults = @($requests | ForEach-Object -Parallel {
                $watch = [Diagnostics.Stopwatch]::StartNew(); try { $reply = Invoke-WebRequest -Uri "$using:ApiBaseUrl$($_.Path)" -Method GET -Headers @{ Cookie = $_.Cookie; 'X-CSRF-TOKEN' = $_.Csrf } -UseBasicParsing -SkipHttpErrorCheck -TimeoutSec $using:DurationSeconds; $watch.Stop(); [pscustomobject]@{ TenantId = $_.TenantId; LegalEntityId = $_.LegalEntityId; Owner = $_.Owner; Operation = $_.Operation; Success = ([int]$reply.StatusCode -eq 200); Reconciled = $true; IdempotencyReplay = $false; Milliseconds = [Math]::Round($watch.Elapsed.TotalMilliseconds, 2); StatusCode = [int]$reply.StatusCode } } catch { $watch.Stop(); [pscustomobject]@{ TenantId = $_.TenantId; LegalEntityId = $_.LegalEntityId; Owner = $_.Owner; Operation = $_.Operation; Success = $false; Reconciled = $false; IdempotencyReplay = $false; Milliseconds = [Math]::Round($watch.Elapsed.TotalMilliseconds, 2); StatusCode = 0 } }
            } -ThrottleLimit $level)
            foreach ($item in $readResults) { $results.Add($item) }
        }
    }

    foreach ($operation in @($operations | Where-Object kind -eq 'write')) {
        if ([DateTimeOffset]::UtcNow -ge $deadline) { throw 'Mixed workload duration budget expired before owner writes.' }
        $session = $sessions[[string]$operation.identity]
        $entityId = [Guid]$operation.legalEntityId
        $bodyJson = ($operation.body | ConvertTo-Json -Compress -Depth 12).Replace('{{runId}}', $runId).Replace('{{legalEntityId}}', $entityId.ToString('D'))
        $body = $bodyJson | ConvertFrom-Json
        $path = Resolve-ScenarioPath -Template ([string]$operation.path) -EntityId $entityId
        $key = ([string]$operation.idempotencyKey).Replace('{{runId}}', $runId)
        $created = Invoke-OwnerHttp -Session $session -Method 'POST' -Path $path -Body $body -IdempotencyKey $key
        if (-not $created.Success) { throw "Owner write '$($operation.owner)/$($operation.name)' failed with HTTP $($created.StatusCode); response content was suppressed." }
        $createdJson = $created.Content | ConvertFrom-Json
        $recordId = [Guid](Get-JsonPathValue -Json $createdJson -Path ([string]$operation.responseIdPath))
        if ($recordId -eq [Guid]::Empty) { throw "Owner write '$($operation.owner)/$($operation.name)' did not return the configured record ID." }
        $createdWrite = [pscustomobject]@{ Operation = $operation; Session = $session; RecordId = $recordId; Path = $path }
        if (-not [string]::IsNullOrWhiteSpace([string]$operation.cleanupPath)) { $createdWrites.Add($createdWrite) }
        $results.Add([pscustomobject]@{ TenantId = [string]$operation.tenantId; LegalEntityId = [string]$operation.legalEntityId; Owner = [string]$operation.owner; Operation = [string]$operation.name; Success = $true; Reconciled = $false; IdempotencyReplay = $false; Milliseconds = $created.Milliseconds; StatusCode = $created.StatusCode })
        if ($operation.idempotencyReplay) {
            $replayCount = ($concurrencyLevels | Measure-Object -Maximum).Maximum
            $replays = @(Invoke-ParallelReplay -Path $path -Method 'POST' -CookieHeader $session.CookieHeader -CsrfToken $session.CsrfToken -BodyJson $bodyJson -IdempotencyKey $key -Count $replayCount -Level $replayCount)
            foreach ($replay in $replays) {
                $sameId = $false
                if ($replay.Success) { try { $sameId = ([Guid](Get-JsonPathValue -Json ($replay.Content | ConvertFrom-Json) -Path ([string]$operation.responseIdPath))) -eq $recordId } catch { $sameId = $false } }
                $results.Add([pscustomobject]@{ TenantId = [string]$operation.tenantId; LegalEntityId = [string]$operation.legalEntityId; Owner = [string]$operation.owner; Operation = "$($operation.name).same-key-replay"; Success = ($replay.Success -and $sameId); Reconciled = $sameId; IdempotencyReplay = $true; Milliseconds = $replay.Milliseconds; StatusCode = $replay.StatusCode })
            }
        }
        $readBackPath = Resolve-ScenarioPath -Template ([string]$operation.readBackPath) -EntityId $entityId -RecordId $recordId
        $readBack = Invoke-OwnerHttp -Session $session -Method 'GET' -Path $readBackPath
        $readBackMatches = $false
        if ($readBack.Success) { try { $readBackMatches = ([Guid](Get-JsonPathValue -Json ($readBack.Content | ConvertFrom-Json) -Path ([string]$operation.readBackIdPath))) -eq $recordId } catch { $readBackMatches = $false } }
        $results.Add([pscustomobject]@{ TenantId = [string]$operation.tenantId; LegalEntityId = [string]$operation.legalEntityId; Owner = [string]$operation.owner; Operation = "$($operation.name).owner-readback"; Success = ($readBack.Success -and $readBackMatches); Reconciled = ($readBack.Success -and $readBackMatches); IdempotencyReplay = $false; Milliseconds = $readBack.Milliseconds; StatusCode = $readBack.StatusCode })
    }

    foreach ($probe in $scenario.isolationProbes) {
        if ([DateTimeOffset]::UtcNow -ge $deadline) { throw 'Mixed workload duration budget expired before isolation probes.' }
        $session = $sessions[[string]$probe.identity]
        $path = Resolve-ScenarioPath -Template ([string]$probe.path) -EntityId ([Guid]$probe.targetLegalEntityId)
        $probeResult = Invoke-OwnerHttp -Session $session -Method 'GET' -Path $path
        $allowed = @($probe.expectedStatusCodes | ForEach-Object { [int]$_ }) -contains $probeResult.StatusCode
        $scopeLabel = [string]$probe.scope
        $results.Add([pscustomobject]@{ TenantId = [string]$probe.targetTenantId; LegalEntityId = [string]$probe.targetLegalEntityId; Owner = 'Authorization'; Operation = "$scopeLabel-isolation-denial"; Success = $allowed; Reconciled = $allowed; IdempotencyReplay = $false; Milliseconds = $probeResult.Milliseconds; StatusCode = $probeResult.StatusCode })
    }
}
catch { $failure = $_.Exception.Message }
finally {
    foreach ($createdWrite in $createdWrites) {
        $operation = $createdWrite.Operation
        try {
            $cleanupPath = Resolve-ScenarioPath -Template ([string]$operation.cleanupPath) -EntityId ([Guid]$operation.legalEntityId) -RecordId $createdWrite.RecordId
            $cleanupBody = if ($operation.cleanupBody) { (($operation.cleanupBody | ConvertTo-Json -Compress -Depth 12).Replace('{{runId}}', $runId).Replace('{{recordId}}', $createdWrite.RecordId.ToString('D')) | ConvertFrom-Json) } else { $null }
            $cleanup = Invoke-OwnerHttp -Session $createdWrite.Session -Method ([string]$operation.cleanupMethod) -Path $cleanupPath -Body $cleanupBody
            $results.Add([pscustomobject]@{ TenantId = [string]$operation.tenantId; LegalEntityId = [string]$operation.legalEntityId; Owner = [string]$operation.owner; Operation = "$($operation.name).owner-cleanup"; Success = $cleanup.Success; Reconciled = $cleanup.Success; IdempotencyReplay = $false; Milliseconds = $cleanup.Milliseconds; StatusCode = $cleanup.StatusCode })
            if (-not $cleanup.Success -and -not $failure) { $failure = "Owner cleanup '$($operation.owner)/$($operation.name)' failed with HTTP $($cleanup.StatusCode)." }
        }
        catch { if (-not $failure) { $failure = "Owner cleanup '$($operation.owner)/$($operation.name)' failed; response content was suppressed." } }
    }
    foreach ($session in $sessions.Values) { $session.Web.Cookies = [Net.CookieContainer]::new() }
}

$summary = Summarize-MixedWorkloadResults -Results @($results)
$report = [ordered]@{ schemaVersion = 1; status = if ($null -eq $failure -and $summary.Passed) { 'verified' } else { 'failed' }; runId = $runId; sourceCommit = (& git rev-parse HEAD).Trim(); apiOrigin = $ApiBaseUrl; startedAtUtc = $startedAt.ToString('O'); completedAtUtc = [DateTimeOffset]::UtcNow.ToString('O'); durationSeconds = $DurationSeconds; requestsPerReadOperation = $RequestsPerReadOperation; concurrencyLevels = $concurrencyLevels; resourceSnapshot = $resourceSnapshot; summary = $summary; results = @($results); failure = $failure }
$report | ConvertTo-Json -Depth 20 | Set-Content -LiteralPath $resolvedOutput -Encoding UTF8
if ($report.status -ne 'verified') { throw "Mixed owner workload failed. Sanitized evidence: $resolvedOutput" }
Write-Output "Mixed owner workload verified: $resolvedOutput"
