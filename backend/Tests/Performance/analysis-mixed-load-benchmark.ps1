[CmdletBinding()]
param(
    [string]$TemplateDatabase = 'todir_analysis_reliability_20261128c',
    [string]$PostgresContainer = 'todir-postgres-1',
    [int]$PostgresPort = 15432,
    [string]$RuntimePassword = 'todir-app-dev',
    [string]$PostgresAdminPassword = 'LocalPostgres-2026-Module28!',
    [string]$SeedPassword = 'TodirDev2026!',
    [int]$OperationalRequests = 120,
    [int]$OperationalConcurrency = 8,
    [int]$WarmupRequests = 16,
    [int]$AnalysisConcurrency = 4,
    [int]$AnalysisLeaseSeconds = 30,
    [int]$SyntheticOpenItems = 20000,
    [string]$ApiPortBase = '5291',
    [string]$ScenarioOrder = 'a,b,c,d,e',
    [string]$ArtifactDirectory = ''
)

$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest
Add-Type -AssemblyName System.Net.Http

$repo = (Resolve-Path (Join-Path $PSScriptRoot '..\..\..')).Path
$runId = ('{0}_{1}_{2}' -f (Get-Date -Format 'yyyyMMddHHmmss'), $PID, ([Guid]::NewGuid().ToString('N').Substring(0, 8))).ToLowerInvariant()
$artifactRoot = if ([string]::IsNullOrWhiteSpace($ArtifactDirectory)) { Join-Path $repo "artifacts\performance\analysis-mixed-load\$runId" } else { [IO.Path]::GetFullPath($ArtifactDirectory) }
New-Item -ItemType Directory -Path $artifactRoot -Force | Out-Null
$databasePrefix = "todir_analysis_mix_$runId"
$databasePrefix = $databasePrefix -replace '[^a-z0-9_]', '_'
$databases = @('a', 'b', 'c', 'd', 'e') | ForEach-Object { "$databasePrefix`_$($_)" }
$apiPort = [int]$ApiPortBase
$workerPort = $apiPort + 100
$apiProcess = $null
$workerProcess = $null
$samplerJobs = @()
$createdDatabases = @()
$sessions = @()
$scenarioNames = @('a','b','c','d','e')
$scenarioOrderValues = @($ScenarioOrder.Split(',') | ForEach-Object { $_.Trim().ToLowerInvariant() } | Where-Object { $_ })
if ($scenarioOrderValues.Count -ne $scenarioNames.Count -or @($scenarioOrderValues | Sort-Object -Unique).Count -ne $scenarioNames.Count -or @($scenarioOrderValues | Where-Object { $_ -notin $scenarioNames }).Count -gt 0) {
    throw "ScenarioOrder must contain each of a,b,c,d,e exactly once. Received '$ScenarioOrder'."
}

function Assert-DatabaseName([string]$name) {
    if ($name -notmatch '^todir_analysis_mix_[a-z0-9_]+$') { throw "Refusing non-disposable database name '$name'." }
}

function Invoke-Docker([string[]]$arguments) {
    $result = & docker @arguments
    if ($LASTEXITCODE -ne 0) { throw "Docker command failed: docker $($arguments -join ' ')" }
    return @($result)
}

function Invoke-Sql([string]$database, [string]$sql) {
    Assert-DatabaseName $database
    return ((Invoke-Docker @('exec', $PostgresContainer, 'psql', '-U', 'postgres', '-d', $database, '-v', 'ON_ERROR_STOP=1', '-t', '-A', '-c', $sql)) -join "`n").Trim()
}

function Invoke-AdminSql([string]$sql) {
    return ((Invoke-Docker @('exec', $PostgresContainer, 'psql', '-U', 'postgres', '-d', 'postgres', '-v', 'ON_ERROR_STOP=1', '-t', '-A', '-c', $sql)) -join "`n").Trim()
}

function Wait-Http([string]$url, [int]$timeoutSeconds = 60) {
    $until = [DateTimeOffset]::UtcNow.AddSeconds($timeoutSeconds)
    while ([DateTimeOffset]::UtcNow -lt $until) {
        try { $response = Invoke-WebRequest -Uri $url -UseBasicParsing -TimeoutSec 2; if ($response.StatusCode -eq 200) { return } } catch { }
        Start-Sleep -Milliseconds 300
    }
    throw "Endpoint did not become healthy: $url"
}

function Start-Api([string]$database, [int]$port) {
    $env:TODIR_DATABASE_CONNECTION = "Host=127.0.0.1;Port=$PostgresPort;Database=$database;Username=erp_app;Password=$RuntimePassword;Include Error Detail=true;Maximum Pool Size=64;Application Name=analysis-mixed-api"
    $env:TODIR_ANALYSIS_WORKER_ENABLED = 'false'
    $env:ASPNETCORE_ENVIRONMENT = 'Development'
    $env:DOTNET_ENVIRONMENT = 'Development'
    $env:TODIR_RABBITMQ_HOST = ''
    $env:TODIR_METRICS_ENABLED = 'true'
    $env:TODIR_RATE_LIMIT_API_PERMITS = '100000'
    $env:TODIR_RATE_LIMIT_AUTH_PERMITS = '100000'
    $env:TODIR_AUTHORIZATION_REQUEST_CACHE_ENABLED = 'false'
    $env:TODIR_FILE_LOGGING_ENABLED = 'false'
    $stdout = Join-Path $artifactRoot "api-$database.out.log"
    $stderr = Join-Path $artifactRoot "api-$database.err.log"
    $dll = Join-Path $repo 'backend\Api\bin\Release\net10.0\Api.dll'
    if (-not (Test-Path -LiteralPath $dll)) { throw "Build the Release API before running this harness: $dll" }
    $process = Start-Process dotnet -ArgumentList @($dll, '--urls', "http://127.0.0.1:$port") -WorkingDirectory $repo -RedirectStandardOutput $stdout -RedirectStandardError $stderr -WindowStyle Hidden -PassThru
    [void](Wait-Http "http://127.0.0.1:$port/health")
    return ,$process
}

function Start-AnalysisWorker([string]$database, [int]$port) {
    $env:TODIR_DATABASE_CONNECTION = "Host=127.0.0.1;Port=$PostgresPort;Database=$database;Username=erp_app;Password=$RuntimePassword;Include Error Detail=true;Maximum Pool Size=64;Application Name=analysis-mixed-worker"
    $env:TODIR_ANALYSIS_WORKER_HEALTH_URL = "http://127.0.0.1:$port"
    $env:TODIR_ANALYSIS_WORKER_ENABLED = 'true'
    $env:TODIR_ANALYSIS_MAX_CONCURRENCY = [string]$AnalysisConcurrency
    $env:TODIR_ANALYSIS_LEASE_SECONDS = [string]$AnalysisLeaseSeconds
    $env:TODIR_ANALYSIS_POLL_SECONDS = '1'
    $env:TODIR_ANALYSIS_JOB_TIMEOUT_SECONDS = '300'
    $env:TODIR_RABBITMQ_HOST = ''
    $stdout = Join-Path $artifactRoot "worker-$database.out.log"
    $stderr = Join-Path $artifactRoot "worker-$database.err.log"
    $dll = Join-Path $repo 'backend\AnalysisWorker\bin\Release\net10.0\AnalysisWorker.dll'
    if (-not (Test-Path -LiteralPath $dll)) { throw "Build the Release AnalysisWorker before running this harness: $dll" }
    $process = Start-Process dotnet -ArgumentList @($dll) -WorkingDirectory $repo -RedirectStandardOutput $stdout -RedirectStandardError $stderr -WindowStyle Hidden -PassThru
    [void](Wait-Http "http://127.0.0.1:$port/health/live")
    return ,$process
}

function Stop-Child($process) {
    if ($null -ne $process -and -not $process.HasExited) {
        [void](Stop-Process -Id $process.Id -Force -ErrorAction SilentlyContinue)
        [void]$process.WaitForExit(5000)
    }
}

function Start-ProcessSampler([int]$processId, [string]$name, [string]$database) {
    $path = Join-Path $artifactRoot "resource-$database-$name.csv"
    $job = Start-Job -ArgumentList $processId, $path -ScriptBlock {
        param($pidToSample, $outputPath)
        'TimestampUtc,Pid,WorkingSetBytes,PrivateMemoryBytes,ProcessorTimeMs' | Set-Content $outputPath
        while ($true) {
            try {
                $process = Get-Process -Id $pidToSample -ErrorAction Stop
                Add-Content $outputPath ("{0},{1},{2},{3},{4}" -f [DateTimeOffset]::UtcNow.ToString('o'), $process.Id, $process.WorkingSet64, $process.PrivateMemorySize64, [int]$process.TotalProcessorTime.TotalMilliseconds)
            } catch { break }
            Start-Sleep -Milliseconds 200
        }
    }
    $samplerJobs += $job
}

function Start-PostgresSampler([string]$database) {
    $path = Join-Path $artifactRoot "postgres-$database.csv"
    $job = Start-Job -ArgumentList $database, $path, $PostgresContainer -ScriptBlock {
        param($db, $outputPath, $container)
        'TimestampUtc,Connections,Active,LockWaits,MaxTransactionSeconds' | Set-Content $outputPath
        while ($true) {
            try {
                $line = & docker exec $container psql -U postgres -d $db -t -A -F ',' -c "select count(*),count(*) filter(where state='active'),count(*) filter(where wait_event_type='Lock'),coalesce(max(extract(epoch from(clock_timestamp()-xact_start))) filter(where xact_start is not null),0) from pg_stat_activity where datname='$db'" 2>$null
                if ($line) { Add-Content $outputPath (("{0}," -f [DateTimeOffset]::UtcNow.ToString('o')) + ($line -join '')) }
            } catch { break }
            Start-Sleep -Milliseconds 200
        }
    }
    $samplerJobs += $job
}

function Start-DockerSampler([string]$database) {
    $path = Join-Path $artifactRoot "docker-$database.csv"
    $job = Start-Job -ArgumentList $path, $PostgresContainer -ScriptBlock {
        param($outputPath, $container)
        'TimestampUtc,Container,CPUPerc,MemUsage,MemPerc,NetIO,BlockIO' | Set-Content $outputPath
        while ($true) {
            try {
                $json = & docker stats $container --no-stream --format '{{json .}}' 2>$null
                if ($json) { $s = $json | ConvertFrom-Json; Add-Content $outputPath ("{0},{1},{2},{3},{4},{5},{6}" -f [DateTimeOffset]::UtcNow.ToString('o'), $s.Name, $s.CPUPerc, $s.MemUsage, $s.MemPerc, $s.NetIO, $s.BlockIO) }
            } catch { break }
            Start-Sleep -Seconds 1
        }
    }
    $samplerJobs += $job
}

function Stop-Samplers {
    foreach ($job in @($samplerJobs)) { Stop-Job $job -ErrorAction SilentlyContinue; Receive-Job $job -ErrorAction SilentlyContinue | Out-Null; Remove-Job $job -Force -ErrorAction SilentlyContinue }
    $samplerJobs = @()
}

function New-Session([string]$baseUrl) {
    $handler = [System.Net.Http.HttpClientHandler]::new()
    $handler.UseCookies = $true
    $client = [System.Net.Http.HttpClient]::new($handler)
    $client.Timeout = [TimeSpan]::FromSeconds(60)
    $csrfResponse = $client.GetAsync("$baseUrl/api/v1/auth/csrf").GetAwaiter().GetResult()
    $csrf = $csrfResponse.Content.ReadAsStringAsync().GetAwaiter().GetResult() | ConvertFrom-Json
    $request = [System.Net.Http.HttpRequestMessage]::new([System.Net.Http.HttpMethod]::Post, "$baseUrl/api/v1/auth/login")
    $request.Headers.Add('X-CSRF-TOKEN', $csrf.token)
    $request.Content = [System.Net.Http.StringContent]::new((@{ email = 'admin@atlas.com'; password = $SeedPassword } | ConvertTo-Json -Compress), [Text.Encoding]::UTF8, 'application/json')
    $response = $client.SendAsync($request).GetAwaiter().GetResult()
    $body = $response.Content.ReadAsStringAsync().GetAwaiter().GetResult()
    $request.Dispose()
    if (-not $response.IsSuccessStatusCode) { throw "Login failed: $body" }
    $csrfAfter = $client.GetAsync("$baseUrl/api/v1/auth/csrf").GetAwaiter().GetResult()
    if ($csrfAfter.IsSuccessStatusCode) { $csrf = $csrfAfter.Content.ReadAsStringAsync().GetAwaiter().GetResult() | ConvertFrom-Json }
    $cookies = @($handler.CookieContainer.GetCookies([Uri]$baseUrl) | ForEach-Object { "$($_.Name)=$($_.Value)" }) -join '; '
    if ([string]::IsNullOrWhiteSpace($cookies)) { throw 'Login did not create an authentication cookie.' }
    return [pscustomobject]@{ BaseUrl = $baseUrl; Cookie = $cookies; Csrf = $csrf.token; Client = $client; Handler = $handler }
}

function Invoke-SessionRequest($session, [string]$method, [string]$path, [string]$body = $null, [string]$idempotencyKey = $null) {
    $request = [System.Net.Http.HttpRequestMessage]::new([System.Net.Http.HttpMethod]::$method, "$($session.BaseUrl)$path")
    $request.Headers.Add('Cookie', $session.Cookie)
    if ($method -ne 'Get') { $request.Headers.Add('X-CSRF-TOKEN', $session.Csrf) }
    if (-not [string]::IsNullOrWhiteSpace($idempotencyKey)) { $request.Headers.Add('X-Idempotency-Key', $idempotencyKey) }
    if ($null -ne $body) { $request.Content = [System.Net.Http.StringContent]::new($body, [Text.Encoding]::UTF8, 'application/json') }
    $watch = [Diagnostics.Stopwatch]::StartNew()
    try {
        $response = if ($method -eq 'Get') { $session.Client.GetAsync("$($session.BaseUrl)$path").GetAwaiter().GetResult() } else { $session.Client.SendAsync($request).GetAwaiter().GetResult() }
        $content = $response.Content.ReadAsStringAsync().GetAwaiter().GetResult()
        $watch.Stop()
        return [pscustomobject]@{ StatusCode = [int]$response.StatusCode; Success = $response.IsSuccessStatusCode; Content = $content; Milliseconds = [Math]::Round($watch.Elapsed.TotalMilliseconds, 2) }
    } finally { $request.Dispose() }
}

function Get-Percentile([double[]]$values, [double]$percent, [int]$minimum) {
    $valid = @($values | Where-Object { $_ -ge 0 -and -not [double]::IsNaN($_) -and -not [double]::IsInfinity($_) } | Sort-Object)
    if ($valid.Count -lt $minimum) { return [pscustomobject]@{ Value = $null; Status = 'INSUFFICIENT_SAMPLES'; Samples = $valid.Count } }
    $rank = [Math]::Max(1, [int][Math]::Ceiling($valid.Count * $percent))
    return [pscustomobject]@{ Value = [Math]::Round([double]$valid[$rank - 1], 2); Status = 'MEASURED'; Samples = $valid.Count }
}

function Get-OperationalRequest($session, [string]$entityId, [string]$partyId, [string]$scenario, [int]$index, $preview) {
    $kind = if ($null -ne $preview -and ($index % 10) -ge 8) { 'subledger.application-preview' } elseif (($index % 10) -eq 7) { 'subledger.open-items' } else { 'subledger.party-exposure' }
    if ($kind -eq 'subledger.application-preview') {
        $body = (@{
            legalEntityId = @{ value = $entityId }
            partyId = $preview.PartyId
            direction = 'Receivable'
            idempotencyKey = "analysis-performance-preview-$scenario-$index-$runId"
            applicationDate = (Get-Date).ToUniversalTime().ToString('yyyy-MM-dd')
            settlementDate = (Get-Date).ToUniversalTime().ToString('yyyy-MM-dd')
            actorId = '00000000-0000-0000-0000-000000000001'
            correlationId = [Guid]::NewGuid()
            lines = @(@{ debitItemId = $preview.DebitId; creditItemId = $preview.CreditId; amount = '1'; creditAmount = '1'; expectedDebitVersion = $preview.DebitVersion; expectedCreditVersion = $preview.CreditVersion })
        } | ConvertTo-Json -Compress)
        $method = 'Post'; $path = '/api/v1/subledger/applications/preview'
    } elseif ($kind -eq 'subledger.open-items') {
        $method = 'Get'; $body = $null; $path = "/api/v1/subledger/open-items?partyId=$partyId&legalEntityId=$entityId&direction=Receivable&openOnly=true&limit=50&sort=dueDateAsc"
    } else {
        $method = 'Get'; $body = $null; $path = "/api/v1/subledger/parties/$partyId/exposure?legalEntityId=$entityId&direction=Receivable&asOfDate=$((Get-Date).ToUniversalTime().ToString('yyyy-MM-dd'))"
    }
    $request = [System.Net.Http.HttpRequestMessage]::new([System.Net.Http.HttpMethod]::$method, "$($session.BaseUrl)$path")
    $request.Headers.Add('Cookie', $session.Cookie)
    if ($method -ne 'Get') {
        $request.Headers.Add('X-CSRF-TOKEN', $session.Csrf)
        $request.Content = [System.Net.Http.StringContent]::new($body, [Text.Encoding]::UTF8, 'application/json')
    }
    $startedTick = [Diagnostics.Stopwatch]::GetTimestamp()
    try {
        $task = $session.Client.SendAsync($request, [System.Net.Http.HttpCompletionOption]::ResponseContentRead)
        return [pscustomobject]@{ Request = $request; Task = $task; Kind = $kind; Path = $path; Body = $body; StartedTick = $startedTick }
    } catch {
        $request.Dispose(); throw
    }
}

function Complete-OperationalRequest($entry) {
    try {
        $response = $entry.Task.GetAwaiter().GetResult()
        $content = $response.Content.ReadAsStringAsync().GetAwaiter().GetResult()
        $elapsed = [Diagnostics.Stopwatch]::GetElapsedTime($entry.StartedTick).TotalMilliseconds
        $error = if ($response.IsSuccessStatusCode) { $null } else { "HTTP $([int]$response.StatusCode) $($entry.Path): $content body=$($entry.Body)" }
        return [pscustomobject]@{ StatusCode = [int]$response.StatusCode; Success = $response.IsSuccessStatusCode; Milliseconds = [Math]::Round($elapsed, 2); Error = $error; Kind = $entry.Kind }
    } catch {
        $elapsed = [Diagnostics.Stopwatch]::GetElapsedTime($entry.StartedTick).TotalMilliseconds
        return [pscustomobject]@{ StatusCode = 0; Success = $false; Milliseconds = [Math]::Round($elapsed, 2); Error = $_.Exception.Message; Kind = $entry.Kind }
    } finally {
        try { $entry.Request.Dispose() } catch { }
    }
}

function Invoke-OperationalLoad($session, [string]$entityId, [string]$partyId, [string]$scenario, [int]$requestCount = $OperationalRequests, [bool]$isWarmup = $false, $preview = $null) {
    $startedAt = [DateTimeOffset]::UtcNow
    $startedTick = [Diagnostics.Stopwatch]::GetTimestamp()
    $pending = [System.Collections.Generic.List[object]]::new()
    $results = [System.Collections.Generic.List[object]]::new()
    for ($index = 0; $index -lt $requestCount; $index++) {
        $pending.Add((Get-OperationalRequest $session $entityId $partyId $scenario $index $preview))
        while ($pending.Count -ge $OperationalConcurrency -or ($index -eq $requestCount - 1 -and $pending.Count -gt 0)) {
            $tasks = [System.Threading.Tasks.Task[]]@($pending | ForEach-Object { $_.Task })
            $completedTask = [System.Threading.Tasks.Task]::WhenAny($tasks).GetAwaiter().GetResult()
            $completedIndex = -1
            for ($candidate = 0; $candidate -lt $pending.Count; $candidate++) { if ($pending[$candidate].Task.Id -eq $completedTask.Id) { $completedIndex = $candidate; break } }
            if ($completedIndex -lt 0) { throw 'Unable to match a completed HTTP task to the pending request.' }
            $entry = $pending[$completedIndex]; $pending.RemoveAt($completedIndex); $results.Add((Complete-OperationalRequest $entry))
        }
    }
    $completedAt = [DateTimeOffset]::UtcNow
    if ($isWarmup) { return [pscustomobject]@{ Requests = $results.Count; StartedAtUtc = $startedAt; CompletedAtUtc = $completedAt; ClientElapsedMs = [Math]::Round([Diagnostics.Stopwatch]::GetElapsedTime($startedTick).TotalMilliseconds, 2); RequestMix = @($results | Group-Object Kind | ForEach-Object { [pscustomobject]@{ Kind = $_.Name; Count = $_.Count } }) } }
    $latency = @($results | ForEach-Object { [double]$_.Milliseconds })
    $errors = @($results | Where-Object { -not $_.Success })
    [pscustomobject]@{
        Scenario = $scenario; Operation = 'mixed-subledger-operational'; Requests = $results.Count; Successes = $results.Count - $errors.Count; Errors = $errors.Count; StartedAtUtc = $startedAt; CompletedAtUtc = $completedAt
        WarmupRequests = $WarmupRequests; ClientElapsedMs = [Math]::Round([Diagnostics.Stopwatch]::GetElapsedTime($startedTick).TotalMilliseconds, 2); ClientProcessId = $PID; LoadGenerator = 'System.Net.Http.HttpClient rolling async window'; StartJobCount = 0
        RequestMix = @($results | Group-Object Kind | ForEach-Object { [pscustomobject]@{ Kind = $_.Name; Count = $_.Count } })
        StatusCodes = [pscustomobject]([ordered]@{ '200' = @($results | Where-Object StatusCode -eq 200).Count; '401' = @($results | Where-Object StatusCode -eq 401).Count; '403' = @($results | Where-Object StatusCode -eq 403).Count; '4xx' = @($results | Where-Object { $_.StatusCode -ge 400 -and $_.StatusCode -lt 500 }).Count; '5xx' = @($results | Where-Object { $_.StatusCode -ge 500 }).Count; 'transport' = @($results | Where-Object StatusCode -eq 0).Count })
        ErrorMessages = @($errors | ForEach-Object { $_.Error } | Where-Object { -not [string]::IsNullOrWhiteSpace($_) } | Select-Object -Unique); ErrorRate = [Math]::Round($errors.Count / [Math]::Max(1, $results.Count), 4); ThroughputRps = [Math]::Round($results.Count / [Math]::Max(0.001, [Diagnostics.Stopwatch]::GetElapsedTime($startedTick).TotalSeconds), 2)
        P50 = Get-Percentile $latency .50 2; P95 = Get-Percentile $latency .95 20; P99 = Get-Percentile $latency .99 100; MaxMs = [Math]::Round((($latency | Measure-Object -Maximum).Maximum), 2)
    }
}

function Submit-Analysis($session, [string]$entityId, [string]$key) {
    $body = (@{ legalEntityId = $entityId; pageSize = 500 } | ConvertTo-Json -Compress)
    $response = Invoke-SessionRequest $session 'Post' '/api/v1/analysis/runs' $body $key
    if (-not $response.Success) { throw "Analysis submission failed for ${key}: $($response.StatusCode) $($response.Content)" }
    return ($response.Content | ConvertFrom-Json).runId
}

function Wait-Analysis($session, [string]$runId, [int]$timeoutSeconds = 120) {
    $until = [DateTimeOffset]::UtcNow.AddSeconds($timeoutSeconds)
    while ([DateTimeOffset]::UtcNow -lt $until) {
        $response = Invoke-SessionRequest $session 'Get' "/api/v1/analysis/runs/$runId"
        if ($response.Success) {
            $status = ($response.Content | ConvertFrom-Json).status
            if ($status -notin @('Queued', 'Running')) { return $status }
        }
        Start-Sleep -Milliseconds 500
    }
    return 'Timeout'
}

function Wait-AnalysisRunning([string]$database, [string[]]$runIds, [int]$timeoutSeconds = 30) {
    $until = [DateTimeOffset]::UtcNow.AddSeconds($timeoutSeconds)
    $quoted = ($runIds | ForEach-Object { "'$_'::uuid" }) -join ','
    while ([DateTimeOffset]::UtcNow -lt $until) {
        $running = [int](Invoke-Sql $database "select count(*) from business_analysis.analysis_run where id in ($quoted) and status='Running'")
        if ($running -eq $runIds.Count) { return $true }
        Start-Sleep -Milliseconds 100
    }
    return $false
}

function Get-AnalysisWindows([string]$database, [string[]]$runIds) {
    if ($runIds.Count -eq 0) { return @() }
    $quoted = ($runIds | ForEach-Object { "'$_'::uuid" }) -join ','
    $sql = @"
select id::text || '|' || status || '|' || coalesce(to_char(requested_at at time zone 'UTC','YYYY-MM-DD""T""HH24:MI:SS.MS""Z""'),'') || '|' || coalesce(to_char(started_at at time zone 'UTC','YYYY-MM-DD""T""HH24:MI:SS.MS""Z""'),'') || '|' || coalesce(to_char(completed_at at time zone 'UTC','YYYY-MM-DD""T""HH24:MI:SS.MS""Z""'),'') || '|' || coalesce(failure_code,'')
from business_analysis.analysis_run where id in ($quoted) order by requested_at,id
"@
    $raw = Invoke-Sql $database $sql
    $rows = @($raw -split "`r?`n" | Where-Object { $_ })
    @($rows | Where-Object { $_ } | ForEach-Object {
        $parts = $_ -split '\|'
        [pscustomobject]@{ RunId = $parts[0]; Status = $parts[1]; RequestedAtUtc = $parts[2]; StartedAtUtc = if ($parts[3] -eq '') { $null } else { $parts[3] }; CompletedAtUtc = if ($parts[4] -eq '') { $null } else { $parts[4] }; FailureCode = if ($parts.Count -lt 6 -or $parts[5] -eq '') { $null } else { $parts[5] } }
    })
}

function Get-AnalysisTimeline([string]$database, [string[]]$runIds) {
    $path = Join-Path $artifactRoot "worker-$database.out.log"
    if (-not (Test-Path -LiteralPath $path)) { return @() }
    $allowed = @{}; foreach ($runId in $runIds) { $allowed[$runId] = $true }
    $events = [System.Collections.Generic.List[object]]::new()
    foreach ($line in Get-Content -LiteralPath $path) {
        if ($line -match 'ANALYSIS_PERF phase=["'']?(?<phase>[^ "''}]+)["'']? runId=["'']?(?<run>[0-9a-f-]+)["'']? atUtc=["'']?(?<at>[^ "''}]+)["'']?') {
            if ($allowed.ContainsKey($Matches.run)) { $events.Add([pscustomobject]@{ RunId = $Matches.run; Phase = $Matches.phase; AtUtc = $Matches.at }) }
        }
    }
    @($events)
}

function Get-AnalysisPublicationSummary([string]$database, [string[]]$runIds) {
    $sourceFacts = [int64](Invoke-Sql $database "select count(*) from finance_subledger.party_open_item where tenant_id='$($ids.Tenant)' and legal_entity_id='$($ids.Entity)' and is_open and direction='Receivable'")
    if (@($runIds).Count -eq 0) {
        return [pscustomobject]@{ SourceFacts = $sourceFacts; ResultRows = 0; EvidenceRows = 0; RecommendationRows = 0; UnresolvedEvidenceReferences = 0 }
    }
    $quoted = (($runIds | ForEach-Object { "'$_'::uuid" }) -join ',')
    $resultRows = [int64](Invoke-Sql $database "select count(*) from business_analysis.analysis_result where run_id in ($quoted)")
    $evidenceRows = [int64](Invoke-Sql $database "select count(*) from business_analysis.analysis_evidence e join business_analysis.analysis_result r on r.id=e.result_id where r.run_id in ($quoted)")
    $recommendationRows = [int64](Invoke-Sql $database "select count(*) from business_analysis.analysis_recommendation n join business_analysis.analysis_result r on r.id=n.result_id where r.run_id in ($quoted)")
    $unresolved = [int64](Invoke-Sql $database @"
select count(*)
from business_analysis.analysis_recommendation n
join business_analysis.analysis_result r on r.id=n.result_id
cross join lateral jsonb_array_elements_text(coalesce(n.evidence_ids, '[]'::jsonb)) evidence_id
where r.run_id in ($quoted)
  and not exists (select 1 from business_analysis.analysis_evidence e where e.id=evidence_id::uuid and e.result_id=n.result_id)
"@)
    return [pscustomobject]@{ SourceFacts = $sourceFacts; ResultRows = $resultRows; EvidenceRows = $evidenceRows; RecommendationRows = $recommendationRows; UnresolvedEvidenceReferences = $unresolved }
}

function Add-Overlap([object]$operational, [object[]]$windows) {
    $loadStart = [DateTimeOffset]$operational.StartedAtUtc; $loadEnd = [DateTimeOffset]$operational.CompletedAtUtc
    $overlaps = @($windows | Where-Object { $null -ne $_ -and $null -ne $_.PSObject.Properties['StartedAtUtc'] -and $null -ne $_.PSObject.Properties['CompletedAtUtc'] -and $_.StartedAtUtc -and $_.CompletedAtUtc -and ([DateTimeOffset]$_.StartedAtUtc -le $loadEnd) -and ([DateTimeOffset]$_.CompletedAtUtc -ge $loadStart) })
    return [pscustomobject]@{ OperationalStartUtc = $loadStart; OperationalEndUtc = $loadEnd; AnalysisWindows = $windows; OverlappingRunIds = @($overlaps | ForEach-Object { $_.RunId }); ActiveOverlapProven = ($overlaps.Count -gt 0) }
}

function Get-ResourceSummary([string]$database, [string]$name) {
    $path = Join-Path $artifactRoot "resource-$database-$name.csv"
    if (-not (Test-Path -LiteralPath $path)) { return $null }
    $rows = @(Import-Csv $path)
    if ($rows.Count -eq 0) { return $null }
    return [pscustomobject]@{ Process = $name; Samples = $rows.Count; PeakWorkingSetMiB = [Math]::Round((@($rows | ForEach-Object { [double]$_.WorkingSetBytes } | Measure-Object -Maximum).Maximum / 1MB), 2); PeakPrivateMiB = [Math]::Round((@($rows | ForEach-Object { [double]$_.PrivateMemoryBytes } | Measure-Object -Maximum).Maximum / 1MB), 2); ProcessorTimeMs = [int]($rows[-1].ProcessorTimeMs - $rows[0].ProcessorTimeMs) }
}

function Get-DbSummary([string]$database) {
    $value = Invoke-Sql $database "select json_build_object('connections',count(*),'active',count(*) filter(where state='active'),'lockWaits',count(*) filter(where wait_event_type='Lock'),'maxTransactionSeconds',coalesce(max(extract(epoch from(clock_timestamp()-xact_start))) filter(where xact_start is not null),0)) from pg_stat_activity where datname='$database'"
    return $value | ConvertFrom-Json
}

function Add-SyntheticItems([string]$database, [int]$count, [string]$tenantId, [string]$entityId, [string]$partyId) {
    if ($count -lt 1) { return }
    $batchSize = 5000
    for ($offset = 0; $offset -lt $count; $offset += $batchSize) {
        $start = $offset + 1
        $end = [Math]::Min($count, $offset + $batchSize)
        $sql = @"
insert into finance_subledger.party_open_item(
 tenant_id,legal_entity_id,id,party_id,direction,polarity,source_type,source_reference,source_display_number,
 document_date,posting_date,due_date,transaction_currency,original_transaction_amount,settled_transaction_amount,open_transaction_amount,
 base_currency,original_base_amount,settled_base_carrying_amount,open_base_carrying_amount,control_account_role,control_account_reference,
 control_configuration_reference,historic_fx_snapshot,source_version,source_payload_hash,status,is_open,row_version,created_at)
select '$tenantId'::uuid,'$entityId'::uuid,md5('analysis-mixed-'||g)::uuid,'$partyId'::uuid,'Receivable','Debit','Invoice',
 'ANALYSIS-MIX-'||g,'ANALYSIS-MIX-'||g,current_date,current_date,current_date-1,'EGP',100,0,100,'EGP',100,0,100,
 'Receivable','role:Receivable','configuration:performance-v1',null,1,repeat('d',64),'Open',true,1,clock_timestamp()
from generate_series($start,$end) g
on conflict do nothing;
"@
        Invoke-Sql $database $sql | Out-Null
    }
}

function Run-Scenario([string]$name, [bool]$startWorker, [int]$workerConcurrency, [bool]$runAnalysis, [int]$analysisCount, [bool]$killAndRecover) {
    $database = "$databasePrefix`_$name"
    $port = $apiPort + ([array]::IndexOf(@('a','b','c','d','e'), $name) * 10)
    $workerHealth = $workerPort + ([array]::IndexOf(@('a','b','c','d','e'), $name) * 10)
    Write-Host "SCENARIO_START name=$name database=$database apiPort=$port worker=$startWorker"
    $script:apiProcess = Start-Api $database $port
    Write-Host "API_STARTED name=$name pid=$($apiProcess.Id)"
    $script:sessions += New-Session "http://127.0.0.1:$port"
    Write-Host "SESSION_READY name=$name"
    $session = $sessions[-1]
    $script:workerProcess = $null
    if ($startWorker) {
        $env:TODIR_ANALYSIS_MAX_CONCURRENCY = [string]$workerConcurrency
        $script:workerProcess = Start-AnalysisWorker $database $workerHealth
        Write-Host "WORKER_STARTED name=$name pid=$($workerProcess.Id)"
    }
    Write-Host "API_SAMPLER_START name=$name"
    Start-ProcessSampler $apiProcess.Id 'api' $database
    if ($null -ne $workerProcess) { Start-ProcessSampler $workerProcess.Id 'worker' $database }
    Write-Host "SAMPLERS_READY name=$name"
    Start-PostgresSampler $database
    Start-DockerSampler $database
    Start-ProcessSampler $PID 'loadgen' $database
    Write-Host "WARMUP_START name=$name requests=$WarmupRequests"
    $warmup = Invoke-OperationalLoad $session $entityId $partyId $name $WarmupRequests $true $preview
    Write-Host "WARMUP_END name=$name"
    $runIds = @()
    $analysisStatuses = @()
    if ($runAnalysis) {
        foreach ($i in 1..$analysisCount) { $runIds += Submit-Analysis $session $entityId ("mixed-$name-$i-$runId") }
        if (-not (Wait-AnalysisRunning $database $runIds)) { throw "Analysis did not enter Running for scenario $name before the measured interval." }
        if ($killAndRecover) {
            Stop-Child $workerProcess
            $script:workerProcess = $null
        }
    }
    Write-Host "OPERATIONAL_LOAD_START name=$name"
    $operational = Invoke-OperationalLoad $session $entityId $partyId $name $OperationalRequests $false $preview
    Write-Host "OPERATIONAL_LOAD_END name=$name"
    if ($killAndRecover) {
        $script:workerProcess = Start-AnalysisWorker $database $workerHealth
        Start-ProcessSampler $workerProcess.Id 'worker-recovery' $database
    }
    if ($runAnalysis) { foreach ($run in $runIds) { $analysisStatuses += Wait-Analysis $session $run 120 } }
    $analysisWindows = Get-AnalysisWindows $database $runIds
    $analysisTimeline = Get-AnalysisTimeline $database $runIds
    $overlap = Add-Overlap $operational $analysisWindows
    $db = Get-DbSummary $database
    $publication = Get-AnalysisPublicationSummary $database $runIds
    Stop-Samplers
    Stop-Child $workerProcess
    Stop-Child $apiProcess
    $script:workerProcess = $null
    $script:apiProcess = $null
    [pscustomobject]@{ Scenario = $name; Operational = $operational; Warmup = $warmup; AnalysisRuns = $runIds.Count; AnalysisStatuses = @($analysisStatuses); AnalysisWindows = $analysisWindows; AnalysisTimeline = $analysisTimeline; Overlap = $overlap; Database = $database; DatabaseSnapshot = $db; Publication = $publication; Api = Get-ResourceSummary $database 'api'; Worker = Get-ResourceSummary $database 'worker'; WorkerRecovery = Get-ResourceSummary $database 'worker-recovery'; LoadGenerator = Get-ResourceSummary $database 'loadgen'; DockerSamples = @(Import-Csv (Join-Path $artifactRoot "docker-$database.csv")) }
}

try {
    $templateSafe = $TemplateDatabase -replace "'", "''"
    $ids = [ordered]@{ Tenant = ''; Entity = ''; Party = ''; PreviewParty = ''; PreviewDebit = ''; PreviewCredit = ''; PreviewDebitVersion = ''; PreviewCreditVersion = '' }
    $ids.Tenant = (Invoke-Docker @('exec', $PostgresContainer, 'psql', '-U', 'postgres', '-d', $TemplateDatabase, '-t', '-A', '-c', "select id::text from platform.tenant where slug='atlas-trading' limit 1") -join '').Trim()
    $ids.Entity = (Invoke-Docker @('exec', $PostgresContainer, 'psql', '-U', 'postgres', '-d', $TemplateDatabase, '-t', '-A', '-c', "select id::text from platform.legal_entity where tenant_id='$($ids.Tenant)' and status='Active' order by id limit 1") -join '').Trim()
    $ids.Party = (Invoke-Docker @('exec', $PostgresContainer, 'psql', '-U', 'postgres', '-d', $TemplateDatabase, '-t', '-A', '-c', "select oi.party_id::text from finance_subledger.party_open_item oi join foundation_directory.party p on p.id=oi.party_id and p.tenant_id=oi.tenant_id where oi.tenant_id='$($ids.Tenant)' and oi.legal_entity_id='$($ids.Entity)' and oi.is_open and oi.direction='Receivable' and p.status='Active' group by oi.party_id having count(*) filter(where oi.polarity='Debit') > 0 and count(*) filter(where oi.polarity='Credit') > 0 order by count(*) desc,oi.party_id limit 1") -join '').Trim()
    $previewRow = (Invoke-Docker @('exec', $PostgresContainer, 'psql', '-U', 'postgres', '-d', $TemplateDatabase, '-t', '-A', '-F', '|', '-c', "select (select party_id::text from finance_subledger.party_open_item where tenant_id='$($ids.Tenant)' and legal_entity_id='$($ids.Entity)' and is_open and direction='Receivable' and party_id='$($ids.Party)' and polarity='Credit' order by id limit 1),(select id::text from finance_subledger.party_open_item where tenant_id='$($ids.Tenant)' and legal_entity_id='$($ids.Entity)' and is_open and direction='Receivable' and party_id='$($ids.Party)' and polarity='Debit' order by id limit 1),(select id::text from finance_subledger.party_open_item where tenant_id='$($ids.Tenant)' and legal_entity_id='$($ids.Entity)' and is_open and direction='Receivable' and party_id='$($ids.Party)' and polarity='Credit' order by id limit 1),(select row_version::text from finance_subledger.party_open_item where tenant_id='$($ids.Tenant)' and legal_entity_id='$($ids.Entity)' and is_open and direction='Receivable' and party_id='$($ids.Party)' and polarity='Debit' order by id limit 1),(select row_version::text from finance_subledger.party_open_item where tenant_id='$($ids.Tenant)' and legal_entity_id='$($ids.Entity)' and is_open and direction='Receivable' and party_id='$($ids.Party)' and polarity='Credit' order by id limit 1)") -join '').Trim()
    $previewParts = $previewRow -split '\|'
    if ($previewParts.Count -eq 5) { $ids.PreviewParty = $previewParts[0]; $ids.PreviewDebit = $previewParts[1]; $ids.PreviewCredit = $previewParts[2]; $ids.PreviewDebitVersion = $previewParts[3]; $ids.PreviewCreditVersion = $previewParts[4] }
    if ($ids.Tenant -eq '' -or $ids.Entity -eq '' -or $ids.Party -eq '' -or $ids.PreviewDebit -eq '' -or $ids.PreviewCredit -eq '') { throw 'Template database does not contain the required Atlas scope and preview pair.' }
    $preview = [pscustomobject]@{ PartyId = $ids.PreviewParty; DebitId = $ids.PreviewDebit; CreditId = $ids.PreviewCredit; DebitVersion = [long]$ids.PreviewDebitVersion; CreditVersion = [long]$ids.PreviewCreditVersion }
    $entityId = $ids.Entity
    $partyId = $ids.Party
    $scenarios = @()
    foreach ($scenario in $scenarioOrderValues) {
        $database = "$databasePrefix`_$scenario"
        Assert-DatabaseName $database
        Invoke-AdminSql "create database $database template $TemplateDatabase" | Out-Null
        $createdDatabases += $database
        Add-SyntheticItems $database $SyntheticOpenItems $ids.Tenant $ids.Entity $ids.Party
        try {
            $scenarios += switch ($scenario) {
                'a' { Run-Scenario 'a' $false 0 $false 0 $false; break }
                'b' { Run-Scenario 'b' $true 1 $false 0 $false; break }
                'c' { Run-Scenario 'c' $true 1 $true 1 $false; break }
                'd' { Run-Scenario 'd' $true $AnalysisConcurrency $true $AnalysisConcurrency $false; break }
                'e' { Run-Scenario 'e' $true 1 $true 1 $true; break }
            }
        }
        finally {
            Invoke-AdminSql "drop database if exists $database with (force)" | Out-Null
            $createdDatabases = @($createdDatabases | Where-Object { $_ -ne $database })
        }
    }
    $report = [pscustomobject]@{
        Kind = 'analysis-erp-mixed-load'
        RunId = $runId
        Commit = (& git rev-parse HEAD).Trim()
        GeneratedAtUtc = [DateTimeOffset]::UtcNow
        Environment = [pscustomobject]@{ PostgresContainer = $PostgresContainer; PostgresPort = $PostgresPort; TemplateDatabase = $TemplateDatabase; SyntheticOpenItems = $SyntheticOpenItems; OperationalRequests = $OperationalRequests; WarmupRequests = $WarmupRequests; OperationalConcurrency = $OperationalConcurrency; AnalysisConcurrency = $AnalysisConcurrency; ScenarioOrder = $scenarioOrderValues; LoadGenerator = 'System.Net.Http.HttpClient rolling async window in one PowerShell process; no Start-Job per request'; LeaseSeconds = $AnalysisLeaseSeconds; P99MinimumSamples = 100; Dataset = [pscustomobject]@{ Tenant = $ids.Tenant; LegalEntity = $ids.Entity; Party = $ids.Party; PreviewParty = $ids.PreviewParty } }
        Scenarios = $scenarios
        Limits = @('Disposable local PostgreSQL/API host only.', 'Development Seed plus synthetic open items; not production capacity certification.', 'Operational workload mixes read-only exposure/list reads with Subledger application preview; no financial write is performed by the load.', 'Analysis overlap is proven from analysis_run started_at/completed_at and worker phase markers.', 'P99 is labelled insufficient below 100 measured operational requests.', 'RabbitMQ was unavailable and the bus stopped during this matched local comparison; RabbitMQ connectivity is covered by the separate smoke evidence.')
    }
    $reportPath = Join-Path $artifactRoot "analysis-mixed-load-$runId.json"
    $report | ConvertTo-Json -Depth 30 | Set-Content -LiteralPath $reportPath -Encoding utf8
    $report | ConvertTo-Json -Depth 8
}
finally {
    Stop-Samplers
    Stop-Child $workerProcess
    Stop-Child $apiProcess
    foreach ($session in @($sessions)) { if ($null -ne $session.Client) { $session.Client.Dispose() } }
    foreach ($database in @($createdDatabases)) {
        try { Invoke-AdminSql "drop database if exists $database with (force)" | Out-Null } catch { Write-Warning "Could not drop disposable database ${database}: $($_.Exception.Message)" }
    }
    Remove-Item Env:TODIR_DATABASE_CONNECTION,Env:TODIR_ANALYSIS_WORKER_HEALTH_URL,Env:TODIR_ANALYSIS_WORKER_ENABLED,Env:TODIR_ANALYSIS_MAX_CONCURRENCY,Env:TODIR_ANALYSIS_LEASE_SECONDS,Env:TODIR_ANALYSIS_POLL_SECONDS,Env:TODIR_ANALYSIS_JOB_TIMEOUT_SECONDS -ErrorAction SilentlyContinue
}
