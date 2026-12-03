[CmdletBinding()]
param(
    [string]$SalesTemplate = 'todir_sales03r_20261203',
    [string]$CollectionsTemplate = 'todir_sales05_final_collections_20261203',
    [string]$PostgresContainer = 'todir-postgres-1',
    [string]$RuntimePassword = 'todir-app-dev',
    [string]$SeedPassword = 'TodirDev2026!',
    [string]$ArtifactDirectory = ''
)

$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest
$repo = (Resolve-Path (Join-Path $PSScriptRoot '..\..\..')).Path
$run = ('{0}_{1}' -f (Get-Date -Format 'yyyyMMddHHmmss'), ([Guid]::NewGuid().ToString('N').Substring(0, 8))).ToLowerInvariant()
$artifactRoot = if ($ArtifactDirectory) { [IO.Path]::GetFullPath($ArtifactDirectory) } else { Join-Path $repo "artifacts\analysis-acceptance\sales-runtime\$run" }
New-Item -ItemType Directory -Path $artifactRoot -Force | Out-Null
$prefix = "todir_sales_runtime_$run" -replace '[^a-z0-9_]', '_'
$apiPort = 5397; $workerPort = 5497; $api = $null; $worker = $null; $created = @()

function DockerCall([string[]]$Arguments) { $o=& docker @Arguments; if($LASTEXITCODE -ne 0){throw "docker failed: $($Arguments -join ' ')"}; @($o) }
function Sql([string]$Db,[string]$Query) { (DockerCall @('exec',$PostgresContainer,'psql','-U','postgres','-d',$Db,'-v','ON_ERROR_STOP=1','-t','-A','-c',$Query) -join "`n").Trim() }
function Admin([string]$Query) { Sql 'postgres' $Query }
function Wait([string]$Url) { $until=[DateTimeOffset]::UtcNow.AddSeconds(60); while([DateTimeOffset]::UtcNow -lt $until){try{$r=Invoke-WebRequest $Url -UseBasicParsing -TimeoutSec 2;if($r.StatusCode -eq 200){return}}catch{};Start-Sleep -Milliseconds 300};throw "not healthy $Url" }
function StartRuntime([string]$Db) {
    $env:TODIR_DATABASE_CONNECTION="Host=127.0.0.1;Port=15432;Database=$Db;Username=erp_app;Password=$RuntimePassword;Include Error Detail=true;Maximum Pool Size=64;Application Name=sales-runtime-acceptance"; $env:TODIR_ANALYSIS_WORKER_ENABLED='false';$env:TODIR_RABBITMQ_HOST='';$env:TODIR_AUTHORIZATION_REQUEST_CACHE_ENABLED='false';$env:TODIR_FILE_LOGGING_ENABLED='false';$env:TODIR_RATE_LIMIT_API_PERMITS='100000';$env:TODIR_RATE_LIMIT_AUTH_PERMITS='100000';$env:ASPNETCORE_ENVIRONMENT='Development';$env:DOTNET_ENVIRONMENT='Development';$env:TODIR_SALES_ANALYSIS_RECOMMENDATIONS_ENABLED='true';$env:TODIR_SALES_ANALYSIS_MATERIALITY_PERCENT='10';$env:TODIR_SALES_ANALYSIS_MINIMUM_POPULATION='1'
    $script:api=Start-Process dotnet -ArgumentList @((Join-Path $repo 'backend\Api\bin\Release\net10.0\Api.dll'),'--urls',"http://127.0.0.1:$apiPort") -WorkingDirectory $repo -RedirectStandardOutput (Join-Path $artifactRoot "api-$Db.log") -RedirectStandardError (Join-Path $artifactRoot "api-$Db.err") -WindowStyle Hidden -PassThru; Wait "http://127.0.0.1:$apiPort/health"
    $env:TODIR_ANALYSIS_WORKER_ENABLED='true';$env:TODIR_ANALYSIS_WORKER_HEALTH_URL="http://127.0.0.1:$workerPort";$env:TODIR_ANALYSIS_POLL_SECONDS='1';$env:TODIR_ANALYSIS_JOB_TIMEOUT_SECONDS='300';$env:TODIR_ANALYSIS_MAX_CONCURRENCY='2'
    $script:worker=Start-Process dotnet -ArgumentList @((Join-Path $repo 'backend\AnalysisWorker\bin\Release\net10.0\AnalysisWorker.dll')) -WorkingDirectory $repo -RedirectStandardOutput (Join-Path $artifactRoot "worker-$Db.log") -RedirectStandardError (Join-Path $artifactRoot "worker-$Db.err") -WindowStyle Hidden -PassThru; Wait "http://127.0.0.1:$workerPort/health/live"
}
function StopRuntime { foreach($p in @($worker,$api)){if($null-ne$p -and -not$p.HasExited){Stop-Process -Id $p.Id -Force -ErrorAction SilentlyContinue;$p.WaitForExit(5000)}};$script:api=$null;$script:worker=$null }
function RunApi([string]$Db,[string]$Code,[string]$Entity,[string]$Key) {
    $ws=New-Object Microsoft.PowerShell.Commands.WebRequestSession;$base="http://127.0.0.1:$apiPort";$csrf=(Invoke-RestMethod "$base/api/v1/auth/csrf" -WebSession $ws).token
    Invoke-RestMethod "$base/api/v1/auth/login" -Method Post -WebSession $ws -Headers @{'X-CSRF-TOKEN'=$csrf} -ContentType 'application/json' -Body (@{email='admin@atlas.com';password=$SeedPassword}|ConvertTo-Json -Compress)|Out-Null
    $csrf=(Invoke-RestMethod "$base/api/v1/auth/csrf" -WebSession $ws).token
    $body=if($Code -eq 'sales-intelligence'){@{code=$Code;legalEntityId=$Entity;fromDate='2026-12-01';toDate='2026-12-03';dateBasis='DocumentDate';pageSize=500}}else{@{legalEntityId=$Entity;dueBefore='2026-12-02';pageSize=100}}
    $sw=[Diagnostics.Stopwatch]::StartNew();$submitted=Invoke-RestMethod "$base/api/v1/analysis/runs" -Method Post -WebSession $ws -Headers @{'X-CSRF-TOKEN'=$csrf;'X-Idempotency-Key'=$Key} -ContentType 'application/json' -Body ($body|ConvertTo-Json -Compress);$sw.Stop();$id=$submitted.runId
    $until=[DateTimeOffset]::UtcNow.AddMinutes(10);do{$state=Invoke-RestMethod "$base/api/v1/analysis/runs/$id" -WebSession $ws; if($state.status -notin @('Queued','Running')){break};Start-Sleep -Milliseconds 500}while([DateTimeOffset]::UtcNow-lt$until)
    $summary=Sql $Db "select json_build_object('runId','$id','status',(select status from business_analysis.analysis_run where id='$id'::uuid),'metrics',(select coalesce(jsonb_agg(jsonb_build_object('code',m->>'code','amount',m->>'amount','currency',m->>'currency')),'[]'::jsonb) from business_analysis.analysis_result r cross join lateral jsonb_array_elements(r.result_json->'metrics') m where r.run_id='$id'::uuid),'evidence',(select count(*) from business_analysis.analysis_evidence e join business_analysis.analysis_result r on r.id=e.result_id where r.run_id='$id'::uuid),'recommendations',(select count(*) from business_analysis.analysis_recommendation n join business_analysis.analysis_result r on r.id=n.result_id where r.run_id='$id'::uuid),'unresolved',(select count(*) from business_analysis.analysis_recommendation n join business_analysis.analysis_result r on r.id=n.result_id cross join lateral jsonb_array_elements_text(coalesce(n.evidence_ids,'[]'::jsonb)) ref where r.run_id='$id'::uuid and not exists(select 1 from business_analysis.analysis_evidence e where e.id=ref::uuid and e.result_id=n.result_id)))" | ConvertFrom-Json
    [pscustomobject]@{Database=$Db;Code=$Code;RunId=$id;Status=$state.status;AcknowledgementMs=[Math]::Round($sw.Elapsed.TotalMilliseconds,2);Summary=$summary}
}
try {
    $specs=@(@{Template=$SalesTemplate;Code='sales-intelligence';Suffix='sales'},@{Template=$CollectionsTemplate;Code='collections-hygiene';Suffix='collections'});$results=@()
    foreach($spec in $specs){$db="$prefix`_$($spec.Suffix)";Write-Host "CREATE $db";Admin "create database $db template $($spec.Template)"|Out-Null;$created+=$db;Write-Host "IDS $db";$ids=Sql $db "select id::text from platform.legal_entity where tenant_id=(select id from platform.tenant where slug='atlas-trading' limit 1) and status='Active' order by id limit 1";Write-Host "START $db";StartRuntime $db;Write-Host "RUN $db";$results+=RunApi $db $spec.Code $ids "sales-runtime-$run-$($spec.Suffix)";Write-Host "STOP $db";StopRuntime;Admin "drop database if exists $db"|Out-Null;$created=@($created|?{$_-ne$db})}
    $report=[pscustomobject]@{Kind='sales-runtime-acceptance';RunId=$run;Commit=((&git rev-parse HEAD).Trim());GeneratedAtUtc=[DateTimeOffset]::UtcNow;Results=$results};$report|ConvertTo-Json -Depth 20|Set-Content (Join-Path $artifactRoot "sales-runtime-$run.json") -Encoding utf8;$report|ConvertTo-Json -Depth 10
}finally{StopRuntime;foreach($db in $created){try{Admin "drop database if exists $db"|Out-Null}catch{}}}
