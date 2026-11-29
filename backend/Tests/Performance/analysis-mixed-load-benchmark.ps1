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
    [int]$AnalysisConcurrency = 4,
    [int]$AnalysisLeaseSeconds = 30,
    [int]$SyntheticOpenItems = 20000,
    [string]$ApiPortBase = '5291',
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

function Invoke-OperationalLoad($session, [string]$entityId, [string]$partyId, [string]$scenario) {
    $path = "/api/v1/subledger/parties/$partyId/exposure?legalEntityId=$entityId&direction=Receivable&asOfDate=$((Get-Date).ToUniversalTime().ToString('yyyy-MM-dd'))"
    $started = [Diagnostics.Stopwatch]::StartNew()
    $url = "$($session.BaseUrl)$path"
    $results = @()
    foreach ($batch in (1..$OperationalRequests | Group-Object -Property { [Math]::Floor(($_ - 1) / $OperationalConcurrency) })) {
        $jobs = @()
        foreach ($item in $batch.Group) {
            $jobs += Start-Job -ArgumentList $url, $session.Cookie -ScriptBlock {
                param($requestUrl, $cookie)
                $headers = @{ Cookie = $cookie }
                $watch = [Diagnostics.Stopwatch]::StartNew()
                try {
                    $response = Invoke-WebRequest -Uri $requestUrl -Method Get -Headers $headers -UseBasicParsing -TimeoutSec 60
                    $watch.Stop()
                    [pscustomobject]@{ StatusCode = [int]$response.StatusCode; Success = ([int]$response.StatusCode -ge 200 -and [int]$response.StatusCode -lt 300); Milliseconds = [Math]::Round($watch.Elapsed.TotalMilliseconds, 2); Error = $null }
                } catch {
                    $watch.Stop()
                    [pscustomobject]@{ StatusCode = 0; Success = $false; Milliseconds = [Math]::Round($watch.Elapsed.TotalMilliseconds, 2); Error = $_.Exception.Message }
                }
            }
        }
        Wait-Job -Job $jobs | Out-Null
        $results += @(Receive-Job -Job $jobs)
        Remove-Job -Job $jobs -Force -ErrorAction SilentlyContinue
    }
    $started.Stop()
    $latency = @($results | ForEach-Object { [double]$_.Milliseconds })
    $errors = @($results | Where-Object { -not $_.Success })
    [pscustomobject]@{
        Scenario = $scenario
        Operation = 'subledger.party.exposure'
        Requests = $results.Count
        Successes = $results.Count - $errors.Count
        Errors = $errors.Count
        StatusCodes = [pscustomobject]([ordered]@{ '200' = @($results | Where-Object StatusCode -eq 200).Count; '401' = @($results | Where-Object StatusCode -eq 401).Count; '403' = @($results | Where-Object StatusCode -eq 403).Count; '4xx' = @($results | Where-Object { $_.StatusCode -ge 400 -and $_.StatusCode -lt 500 }).Count; '5xx' = @($results | Where-Object { $_.StatusCode -ge 500 }).Count; 'transport' = @($results | Where-Object StatusCode -eq 0).Count })
        ErrorMessages = @($errors | ForEach-Object { $_.Error } | Where-Object { -not [string]::IsNullOrWhiteSpace($_) } | Select-Object -Unique)
        ErrorRate = [Math]::Round($errors.Count / [Math]::Max(1, $results.Count), 4)
        ThroughputRps = [Math]::Round($results.Count / [Math]::Max(0.001, $started.Elapsed.TotalSeconds), 2)
        P50 = Get-Percentile $latency .50 2
        P95 = Get-Percentile $latency .95 20
        P99 = Get-Percentile $latency .99 100
        MaxMs = [Math]::Round((($latency | Measure-Object -Maximum).Maximum), 2)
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
    $sql = @"
insert into finance_subledger.party_open_item(
 tenant_id,legal_entity_id,id,party_id,direction,polarity,source_type,source_reference,source_display_number,
 document_date,posting_date,due_date,transaction_currency,original_transaction_amount,settled_transaction_amount,open_transaction_amount,
 base_currency,original_base_amount,settled_base_carrying_amount,open_base_carrying_amount,control_account_role,control_account_reference,
 control_configuration_reference,historic_fx_snapshot,source_version,source_payload_hash,status,is_open,row_version,created_at)
select '$tenantId'::uuid,'$entityId'::uuid,md5('analysis-mixed-'||g)::uuid,'$partyId'::uuid,'Receivable','Debit','Invoice',
 'ANALYSIS-MIX-'||g,'ANALYSIS-MIX-'||g,current_date,current_date,current_date-1,'EGP',100,0,100,'EGP',100,0,100,
 'Receivable','role:Receivable','configuration:performance-v1',null,1,repeat('d',64),'Open',true,1,clock_timestamp()
from generate_series(1,$count) g
on conflict do nothing;
"@
    Invoke-Sql $database $sql | Out-Null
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
    $runIds = @()
    $analysisStatuses = @()
    if ($runAnalysis) {
        foreach ($i in 1..$analysisCount) { $runIds += Submit-Analysis $session $entityId ("mixed-$name-$i-$runId") }
        if ($killAndRecover) {
            $running = $false
            $until = [DateTimeOffset]::UtcNow.AddSeconds(10)
            while (-not $running -and [DateTimeOffset]::UtcNow -lt $until) {
                $status = (Invoke-SessionRequest $session 'Get' "/api/v1/analysis/runs/$($runIds[0])").Content | ConvertFrom-Json
                $running = $status.status -eq 'Running'
                if (-not $running) { Start-Sleep -Milliseconds 250 }
            }
            Stop-Child $workerProcess
            $script:workerProcess = $null
        }
    }
    Write-Host "OPERATIONAL_LOAD_START name=$name"
    $operational = Invoke-OperationalLoad $session $entityId $partyId $name
    Write-Host "OPERATIONAL_LOAD_END name=$name"
    if ($killAndRecover) {
        $script:workerProcess = Start-AnalysisWorker $database $workerHealth
    }
    if ($runAnalysis) { foreach ($run in $runIds) { $analysisStatuses += Wait-Analysis $session $run 120 } }
    $db = Get-DbSummary $database
    Stop-Samplers
    Stop-Child $workerProcess
    Stop-Child $apiProcess
    $script:workerProcess = $null
    $script:apiProcess = $null
    [pscustomobject]@{ Scenario = $name; Operational = $operational; AnalysisRuns = $runIds.Count; AnalysisStatuses = @($analysisStatuses); Database = $database; DatabaseSnapshot = $db; Api = Get-ResourceSummary $database 'api'; Worker = Get-ResourceSummary $database 'worker'; DockerSamples = @(Import-Csv (Join-Path $artifactRoot "docker-$database.csv")) }
}

try {
    $templateSafe = $TemplateDatabase -replace "'", "''"
    $ids = [ordered]@{ Tenant = ''; Entity = ''; Party = '' }
    $ids.Tenant = (Invoke-Docker @('exec', $PostgresContainer, 'psql', '-U', 'postgres', '-d', $TemplateDatabase, '-t', '-A', '-c', "select id::text from platform.tenant where slug='atlas-trading' limit 1") -join '').Trim()
    $ids.Entity = (Invoke-Docker @('exec', $PostgresContainer, 'psql', '-U', 'postgres', '-d', $TemplateDatabase, '-t', '-A', '-c', "select id::text from platform.legal_entity where tenant_id='$($ids.Tenant)' and status='Active' order by id limit 1") -join '').Trim()
    $ids.Party = (Invoke-Docker @('exec', $PostgresContainer, 'psql', '-U', 'postgres', '-d', $TemplateDatabase, '-t', '-A', '-c', "select party_id::text from finance_subledger.party_open_item where tenant_id='$($ids.Tenant)' and legal_entity_id='$($ids.Entity)' and is_open order by id limit 1") -join '').Trim()
    if ($ids.Tenant -eq '' -or $ids.Entity -eq '' -or $ids.Party -eq '') { throw 'Template database does not contain the required Atlas scope.' }
    foreach ($database in $databases) {
        Assert-DatabaseName $database
        Invoke-AdminSql "create database $database template $TemplateDatabase" | Out-Null
        $createdDatabases += $database
        Add-SyntheticItems $database $SyntheticOpenItems $ids.Tenant $ids.Entity $ids.Party
    }
    $entityId = $ids.Entity
    $partyId = $ids.Party
    $scenarios = @()
    $scenarios += Run-Scenario 'a' $false 0 $false 0 $false
    $scenarios += Run-Scenario 'b' $true 1 $false 0 $false
    $scenarios += Run-Scenario 'c' $true 1 $true 1 $false
    $scenarios += Run-Scenario 'd' $true $AnalysisConcurrency $true $AnalysisConcurrency $false
    $scenarios += Run-Scenario 'e' $true 1 $true 1 $true
    $report = [pscustomobject]@{
        Kind = 'analysis-erp-mixed-load'
        RunId = $runId
        Commit = (& git rev-parse HEAD).Trim()
        GeneratedAtUtc = [DateTimeOffset]::UtcNow
        Environment = [pscustomobject]@{ PostgresContainer = $PostgresContainer; PostgresPort = $PostgresPort; TemplateDatabase = $TemplateDatabase; SyntheticOpenItems = $SyntheticOpenItems; OperationalRequests = $OperationalRequests; OperationalConcurrency = $OperationalConcurrency; AnalysisConcurrency = $AnalysisConcurrency; LeaseSeconds = $AnalysisLeaseSeconds; P99MinimumSamples = 100; Dataset = [pscustomobject]@{ Tenant = $ids.Tenant; LegalEntity = $ids.Entity; Party = $ids.Party } }
        Scenarios = $scenarios
        Limits = @('Disposable local PostgreSQL/API host only.', 'Development Seed plus synthetic open items; not production capacity certification.', 'Operational workload uses read-only Subledger exposure requests.', 'P99 is labelled insufficient below 100 measured operational requests.', 'RabbitMQ was unavailable and the bus stopped during this matched local comparison; RabbitMQ connectivity is covered by the separate smoke evidence.')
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
