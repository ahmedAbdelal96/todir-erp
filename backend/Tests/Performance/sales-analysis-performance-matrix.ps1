[CmdletBinding()]
param(
    [string]$TemplateDatabase = 'todir_sales03r_20261203',
    [string]$PostgresContainer = 'todir-postgres-1',
    [string]$RuntimePassword = 'todir-app-dev',
    [string]$SeedPassword = 'TodirDev2026!',
    [string]$PostgresAdminPassword = 'odir-admin-dev-only-2026',
    [string]$Sizes = '1000,5000,10000',
    [int]$MaxFacts = 10000,
    [int]$ApiPort = 5391,
    [int]$WorkerPort = 5491,
    [string]$ArtifactDirectory = ''
)

$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest
Add-Type -AssemblyName System.Net.Http

$repo = (Resolve-Path (Join-Path $PSScriptRoot '..\..\..')).Path
$run = ('{0}_{1}' -f (Get-Date -Format 'yyyyMMddHHmmss'), ([Guid]::NewGuid().ToString('N').Substring(0, 8))).ToLowerInvariant()
$artifactRoot = if ([string]::IsNullOrWhiteSpace($ArtifactDirectory)) { Join-Path $repo "artifacts\performance\sales-analysis\$run" } else { [IO.Path]::GetFullPath($ArtifactDirectory) }
New-Item -ItemType Directory -Path $artifactRoot -Force | Out-Null
$databasePrefix = "todir_sales_perf_$run" -replace '[^a-z0-9_]', '_'
$created = [System.Collections.Generic.List[string]]::new()
$api = $null
$worker = $null
$rows = [System.Collections.Generic.List[object]]::new()

function Assert-Disposable([string]$database) {
    if ($database -notmatch '^todir_sales_perf_[a-z0-9_]+$') { throw "Refusing non-disposable database '$database'." }
}
function Ensure-SalesPermissions([string]$Database) {
    $permissions = @('analysis.sales-intelligence.run.create','analysis.sales-intelligence.run.read_own','analysis.sales-intelligence.history.read','analysis.sales-intelligence.result.read','analysis.sales-intelligence.evidence.read','analysis.sales-intelligence.recommendation.read','analysis.sales-intelligence.recommendation.review','analysis.sales-intelligence.run.cancel')
    foreach ($permission in $permissions) {
        $escaped = $permission.Replace("'", "''")
        Invoke-Sql $Database "insert into platform.role_permission(tenant_id,role_id,permission_code) select r.tenant_id,r.id,'$escaped' from platform.role r where r.code='administrator' on conflict do nothing" | Out-Null
    }
}

function Invoke-Docker([string[]]$Arguments) {
    $output = & docker @Arguments
    if ($LASTEXITCODE -ne 0) { throw "Docker command failed: docker $($Arguments -join ' ')" }
    @($output)
}

function Invoke-AdminSql([string]$Sql) {
    Invoke-Docker @('exec', $PostgresContainer, 'psql', '-U', 'postgres', '-d', 'postgres', '-v', 'ON_ERROR_STOP=1', '-t', '-A', '-c', $Sql) -join "`n"
}

function Invoke-Sql([string]$Database, [string]$Sql) {
    Assert-Disposable $Database
    Invoke-Docker @('exec', $PostgresContainer, 'psql', '-U', 'postgres', '-d', $Database, '-v', 'ON_ERROR_STOP=1', '-t', '-A', '-c', $Sql) -join "`n"
}

function Wait-Health([string]$Url, [int]$TimeoutSeconds = 60) {
    $until = [DateTimeOffset]::UtcNow.AddSeconds($TimeoutSeconds)
    while ([DateTimeOffset]::UtcNow -lt $until) {
        try { $response = Invoke-WebRequest -Uri $Url -UseBasicParsing -TimeoutSec 2; if ($response.StatusCode -eq 200) { return } } catch { }
        Start-Sleep -Milliseconds 300
    }
    throw "Health endpoint did not become ready: $Url"
}

function Start-Runtime([string]$Database) {
    $connection = "Host=127.0.0.1;Port=15432;Database=$Database;Username=erp_app;Password=$RuntimePassword;Include Error Detail=true;Maximum Pool Size=96;Application Name=sales-performance"
    $env:TODIR_DATABASE_CONNECTION = $connection
    $env:TODIR_ANALYSIS_WORKER_ENABLED = 'false'
    $env:TODIR_AUTHORIZATION_REQUEST_CACHE_ENABLED = 'false'
    $env:TODIR_RABBITMQ_HOST = ''
    $env:TODIR_FILE_LOGGING_ENABLED = 'false'
    $env:TODIR_RATE_LIMIT_API_PERMITS = '100000'
    $env:TODIR_RATE_LIMIT_AUTH_PERMITS = '100000'
    $env:TODIR_SALES_ANALYSIS_RECOMMENDATIONS_ENABLED = 'true'
    $env:TODIR_SALES_ANALYSIS_MATERIALITY_PERCENT = '10'
    $env:TODIR_SALES_ANALYSIS_MINIMUM_POPULATION = '1'
    $env:TODIR_SALES_ANALYSIS_MAX_FACTS = $MaxFacts.ToString([Globalization.CultureInfo]::InvariantCulture)
    $env:ASPNETCORE_ENVIRONMENT = 'Development'
    $env:DOTNET_ENVIRONMENT = 'Development'
    $apiOut = Join-Path $artifactRoot "api-$Database.log"
    $workerOut = Join-Path $artifactRoot "worker-$Database.log"
    $apiDll = Join-Path $repo 'backend\Api\bin\Release\net10.0\Api.dll'
    $workerDll = Join-Path $repo 'backend\AnalysisWorker\bin\Release\net10.0\AnalysisWorker.dll'
    if (-not (Test-Path $apiDll) -or -not (Test-Path $workerDll)) { throw 'Release API and AnalysisWorker must be built before this matrix.' }
    $script:api = Start-Process dotnet -ArgumentList @($apiDll, '--urls', "http://127.0.0.1:$ApiPort") -WorkingDirectory $repo -RedirectStandardOutput $apiOut -RedirectStandardError "$apiOut.err" -WindowStyle Hidden -PassThru
    Wait-Health "http://127.0.0.1:$ApiPort/health"
    $env:TODIR_ANALYSIS_WORKER_ENABLED = 'true'
    $env:TODIR_ANALYSIS_MAX_CONCURRENCY = '2'
    $env:TODIR_ANALYSIS_POLL_SECONDS = '1'
    $env:TODIR_ANALYSIS_JOB_TIMEOUT_SECONDS = '900'
    $env:TODIR_ANALYSIS_WORKER_HEALTH_URL = "http://127.0.0.1:$WorkerPort"
    $script:worker = Start-Process dotnet -ArgumentList @($workerDll) -WorkingDirectory $repo -RedirectStandardOutput $workerOut -RedirectStandardError "$workerOut.err" -WindowStyle Hidden -PassThru
    Wait-Health "http://127.0.0.1:$WorkerPort/health/live"
}

function Stop-Runtime {
    foreach ($process in @($worker, $api)) {
        if ($null -ne $process -and -not $process.HasExited) { Stop-Process -Id $process.Id -Force -ErrorAction SilentlyContinue; $process.WaitForExit(5000) }
    }
    $script:worker = $null; $script:api = $null
}

function New-Session {
    $base = "http://127.0.0.1:$ApiPort"
    $handler = [System.Net.Http.HttpClientHandler]::new(); $handler.UseCookies = $true
    $client = [System.Net.Http.HttpClient]::new($handler); $client.Timeout = [TimeSpan]::FromSeconds(60)
    $csrf = ($client.GetStringAsync("$base/api/v1/auth/csrf").GetAwaiter().GetResult() | ConvertFrom-Json).token
    $login = [System.Net.Http.HttpRequestMessage]::new([System.Net.Http.HttpMethod]::Post, "$base/api/v1/auth/login")
    $login.Headers.Add('X-CSRF-TOKEN', $csrf)
    $login.Content = [System.Net.Http.StringContent]::new((@{ email = 'admin@atlas.com'; password = $SeedPassword } | ConvertTo-Json -Compress), [Text.Encoding]::UTF8, 'application/json')
    $response = $client.SendAsync($login).GetAwaiter().GetResult(); $body = $response.Content.ReadAsStringAsync().GetAwaiter().GetResult(); $login.Dispose()
    if (-not $response.IsSuccessStatusCode) { throw "Login failed: $body" }
    $csrf = ($client.GetStringAsync("$base/api/v1/auth/csrf").GetAwaiter().GetResult() | ConvertFrom-Json).token
    [pscustomobject]@{ Base = $base; Client = $client; Handler = $handler; Csrf = $csrf; Cookie = (@($handler.CookieContainer.GetCookies([Uri]$base) | ForEach-Object { "$($_.Name)=$($_.Value)" }) -join '; ') }
}

function Invoke-Request($Session, [string]$Method, [string]$Path, [string]$Body = $null, [string]$Key = $null) {
    $request = [System.Net.Http.HttpRequestMessage]::new([System.Net.Http.HttpMethod]::$Method, "$($Session.Base)$Path")
    $request.Headers.Add('Cookie', $Session.Cookie)
    if ($Method -ne 'Get') { $request.Headers.Add('X-CSRF-TOKEN', $Session.Csrf) }
    if ($Key) { $request.Headers.Add('X-Idempotency-Key', $Key) }
    if ($Body) { $request.Content = [System.Net.Http.StringContent]::new($Body, [Text.Encoding]::UTF8, 'application/json') }
    $watch = [Diagnostics.Stopwatch]::StartNew()
    try {
        $response = $Session.Client.SendAsync($request).GetAwaiter().GetResult(); $content = $response.Content.ReadAsStringAsync().GetAwaiter().GetResult(); $watch.Stop()
        [pscustomobject]@{ Status = [int]$response.StatusCode; Success = $response.IsSuccessStatusCode; Content = $content; Milliseconds = [Math]::Round($watch.Elapsed.TotalMilliseconds, 2) }
    } finally { $request.Dispose() }
}

function Add-Fixture([string]$Database, [int]$Count, [string]$Tenant, [string]$Entity, [string]$Branch, [string]$Party, [string]$Product, [string]$Uom, [string]$Actor) {
    $sql = @"
with docs as (
 select g,
        md5('sales05-perf-invoice-'||g)::uuid as id,
        case when mod(g,1000)=0 then 'CreditNote' else 'Invoice' end as document_type,
        case when mod(g,1000)=0 then 20::numeric when mod(g,20)=0 then 150::numeric else 100::numeric end as amount,
        case when mod(g,4)=0 then null when mod(g,4)=1 then 'sales' when mod(g,4)=2 then 'projects' else 'service' end as source_module,
        case when mod(g,2)=0 then date '2026-12-02' else date '2026-11-30' end as document_date,
        case when mod(g,10)=0 then 'USD' else 'EGP' end as currency_code
   from generate_series(1,$Count) g
)
insert into business_invoicing.invoice(
  tenant_id,legal_entity_id,id,branch_id,direction,document_type,lifecycle_state,party_id,document_date,posting_date,tax_date,currency_code,price_mode,
  document_discount_amount,document_number,source_module,source_document_id,source_purpose,source_idempotency_key,source_payload_hash,
  net_total,taxable_total,discount_total,charge_total,tax_total,gross_total,rounding_adjustment,finalization_key,finalized_at,finalized_by,row_version,created_at,updated_at)
 select '$Tenant'::uuid,'$Entity'::uuid,id,'$Branch'::uuid,'Receivable',document_type,'Draft','$Party'::uuid,document_date,document_date,document_date,currency_code,'Exclusive',0,
        null,source_module,
        case when source_module is null then null else md5('sales05-perf-source-'||g)::uuid end,
        case when source_module is null then null else 'analysis-perf' end,
        case when source_module is null then null else 'sales05-perf-'||g end,
        case when source_module is null then null else repeat('a',64) end,
        null,null,0,0,null,null,0,null,null,'$Actor'::uuid,1,clock_timestamp(),clock_timestamp()
   from docs;
with docs as (
 select g,
        md5('sales05-perf-invoice-'||g)::uuid as id,
        case when mod(g,1000)=0 then 'CreditNote' else 'Invoice' end as document_type
   from generate_series(1,$Count) g
)
insert into business_invoicing.invoice_line(
 tenant_id,legal_entity_id,invoice_id,id,sequence,product_variant_id,unit_of_measure_id,unit_code_snapshot,description,quantity,line_discount,line_net_total,line_tax_total,line_gross_total,source_line_reference)
select '$Tenant'::uuid,'$Entity'::uuid,d.id,md5('sales05-perf-line-'||d.g||'-'||s)::uuid,s,'$Product'::uuid,'$Uom'::uuid,'EA','Sales performance fixture',1,
       0,case when d.document_type='CreditNote' then 20 when s=2 then 50 else 100 end,0,case when d.document_type='CreditNote' then 20 when s=2 then 50 else 100 end,'sales05-perf-line-'||d.g||'-'||s
  from docs d cross join lateral generate_series(1,case when d.document_type='CreditNote' then 1 when mod(d.g,20)=0 then 2 else 1 end) s;
insert into business_invoicing.invoice_relationship(tenant_id,legal_entity_id,invoice_id,related_invoice_id,relationship_type,amount,reason,created_at)
select '$Tenant'::uuid,'$Entity'::uuid,md5('sales05-perf-invoice-'||g)::uuid,md5('sales05-perf-invoice-'||(g-1))::uuid,'Credits',20,'performance correction',clock_timestamp()
  from generate_series(1000,$Count,1000) g
 where g > 1;
with docs as (
 select g,md5('sales05-perf-invoice-'||g)::uuid as id,
        case when mod(g,1000)=0 then 'CreditNote' else 'Invoice' end as document_type,
        case when mod(g,1000)=0 then 20::numeric when mod(g,20)=0 then 150::numeric else 100::numeric end as amount
   from generate_series(1,$Count) g
)
update business_invoicing.invoice i
   set lifecycle_state='Finalized', document_number='SALES05-PERF-$Count-'||d.g,
       net_total=d.amount,taxable_total=d.amount, tax_total=0, gross_total=d.amount,
       finalization_key='sales05-perf-final-'||d.g, finalized_at=clock_timestamp(), updated_at=clock_timestamp()
  from docs d
 where i.tenant_id='$Tenant'::uuid and i.legal_entity_id='$Entity'::uuid and i.id=d.id;
"@
    Invoke-Sql $Database $sql | Out-Null
}

function Get-Ids {
    $sql = "select (select id::text from platform.tenant where slug='atlas-trading' limit 1)||(select '|'||id::text from platform.legal_entity where tenant_id=(select id from platform.tenant where slug='atlas-trading' limit 1) and status='Active' order by id limit 1)||(select '|'||id::text from foundation_directory.party order by id limit 1)||(select '|'||id::text from foundation_catalog.product_variant order by id limit 1)||(select '|'||id::text from foundation_catalog.uom order by id limit 1)||(select '|'||finalized_by::text from business_invoicing.invoice where lifecycle_state='Finalized' and finalized_by is not null order by id limit 1)"
    $parts = (Invoke-Docker @('exec',$PostgresContainer,'psql','-U','postgres','-d',$TemplateDatabase,'-t','-A','-c',$sql) -join '').Trim() -split '\|'
    if ($parts.Count -ne 6 -or @($parts | Where-Object { [string]::IsNullOrWhiteSpace($_) }).Count -gt 0) { throw "Template fixture IDs are incomplete: $($parts -join '|')" }
    $branch = (Invoke-Docker @('exec',$PostgresContainer,'psql','-U','postgres','-d',$TemplateDatabase,'-t','-A','-c',"select branch_id::text from business_invoicing.invoice where lifecycle_state='Finalized' and branch_id is not null order by id limit 1") -join '').Trim()
    [pscustomobject]@{ Tenant=$parts[0]; Entity=$parts[1]; Party=$parts[2]; Product=$parts[3]; Uom=$parts[4]; Actor=$parts[5]; Branch=$branch }
}

function Assert-TemplateReady {
    $markerExists = (Invoke-Docker @('exec', $PostgresContainer, 'psql', '-U', 'postgres', '-d', $TemplateDatabase, '-t', '-A', '-c', "select to_regclass('business_invoicing.source_change_marker') is not null and to_regclass('business_pos.source_change_marker') is not null") -join '').Trim()
    if ($markerExists -ne 't') {
        throw "Template '$TemplateDatabase' is not a current migrated Analysis fixture: both owner source_change_marker tables are required. Use a migrated disposable template; no database state was changed."
    }
}

function Wait-Run($Session, [string]$RunId, [int]$TimeoutSeconds = 900) {
    $until = [DateTimeOffset]::UtcNow.AddSeconds($TimeoutSeconds)
    $peakWorking = 0L; $peakPrivate = 0L; $cpuStart = if ($null -ne $worker) { $worker.TotalProcessorTime.TotalMilliseconds } else { 0 }; $cpuEnd = $cpuStart
    while ([DateTimeOffset]::UtcNow -lt $until) {
        if ($null -ne $worker -and -not $worker.HasExited) {
            $worker.Refresh(); $peakWorking = [Math]::Max($peakWorking, $worker.WorkingSet64); $peakPrivate = [Math]::Max($peakPrivate, $worker.PrivateMemorySize64); $cpuEnd = $worker.TotalProcessorTime.TotalMilliseconds
        }
        $response = Invoke-Request $Session 'Get' "/api/v1/analysis/runs/$RunId"
        if ($response.Success) { $status = ($response.Content | ConvertFrom-Json).status; if ($status -notin @('Queued','Running')) { return [pscustomobject]@{ Status=$status; PeakWorkerWorkingSetMiB=[Math]::Round($peakWorking/1MB,2); PeakWorkerPrivateMiB=[Math]::Round($peakPrivate/1MB,2); WorkerCpuMs=[Math]::Round($cpuEnd-$cpuStart,2) } } }
        Start-Sleep -Milliseconds 500
    }
    [pscustomobject]@{ Status='Timeout'; PeakWorkerWorkingSetMiB=[Math]::Round($peakWorking/1MB,2); PeakWorkerPrivateMiB=[Math]::Round($peakPrivate/1MB,2); WorkerCpuMs=[Math]::Round($cpuEnd-$cpuStart,2) }
}

function Get-Summary([string]$Database, [string]$RunId) {
    $q = "'$RunId'::uuid"
    $sql = @"
select json_build_object(
 'resultRows',(select count(*) from business_analysis.analysis_result where run_id=$q),
 'evidenceRows',(select count(*) from business_analysis.analysis_evidence e join business_analysis.analysis_result r on r.id=e.result_id where r.run_id=$q),
 'recommendationRows',(select count(*) from business_analysis.analysis_recommendation n join business_analysis.analysis_result r on r.id=n.result_id where r.run_id=$q),
 'unresolved',(select count(*) from business_analysis.analysis_recommendation n join business_analysis.analysis_result r on r.id=n.result_id cross join lateral jsonb_array_elements_text(coalesce(n.evidence_ids,'[]'::jsonb)) ref where r.run_id=$q and not exists(select 1 from business_analysis.analysis_evidence e where e.id=ref::uuid and e.result_id=n.result_id)),
 'evidenceLimit',(select count(*)<=500 from business_analysis.analysis_evidence e join business_analysis.analysis_result r on r.id=e.result_id where r.run_id=$q))
"@
    (Invoke-Sql $Database $sql) | ConvertFrom-Json
}

function Get-Workload([string]$Database, [string]$Tenant, [string]$Entity) {
    $sql = @"
select json_build_object(
 'period', json_build_object('from','2026-12-01','toInclusive','2026-12-03','comparisonFrom','2026-11-28','comparisonToInclusive','2026-11-30'),
 'invoiceDocuments',(select count(distinct i.id) from business_invoicing.invoice i where i.tenant_id='$Tenant'::uuid and i.legal_entity_id='$Entity'::uuid and i.direction='Receivable' and i.lifecycle_state='Finalized' and i.document_date between date '2026-11-28' and date '2026-12-03' and (i.source_module is null or lower(i.source_module)<>'pos')),
 'invoiceLines',(select count(*) from business_invoicing.invoice i join business_invoicing.invoice_line l on l.tenant_id=i.tenant_id and l.legal_entity_id=i.legal_entity_id and l.invoice_id=i.id where i.tenant_id='$Tenant'::uuid and i.legal_entity_id='$Entity'::uuid and i.direction='Receivable' and i.lifecycle_state='Finalized' and i.document_date between date '2026-11-28' and date '2026-12-03' and (i.source_module is null or lower(i.source_module)<>'pos')),
 'posDocuments',(select count(distinct s.id) from business_pos.pos_sale s join business_pos.pos_checkout c on c.tenant_id=s.tenant_id and c.id=s.checkout_id join business_pos.pos_register r on r.tenant_id=s.tenant_id and r.id=s.register_id where s.tenant_id='$Tenant'::uuid and r.legal_entity_id='$Entity'::uuid and s.business_date between date '2026-11-28' and date '2026-12-03' and c.state='Completed' and c.commercial_state='Completed' and s.commercial_state='Completed' and s.accounting_state='Completed'),
 'posLines',(select count(*) from business_pos.pos_sale s join business_pos.pos_sale_line l on l.tenant_id=s.tenant_id and l.sale_id=s.id join business_pos.pos_checkout c on c.tenant_id=s.tenant_id and c.id=s.checkout_id join business_pos.pos_register r on r.tenant_id=s.tenant_id and r.id=s.register_id where s.tenant_id='$Tenant'::uuid and r.legal_entity_id='$Entity'::uuid and s.business_date between date '2026-11-28' and date '2026-12-03' and c.state='Completed' and c.commercial_state='Completed' and s.commercial_state='Completed' and s.accounting_state='Completed')
)
"@
    (Invoke-Sql $Database $sql) | ConvertFrom-Json
}

function Get-WorkerPhases([string]$Database, [string]$RunId) {
    $path = Join-Path $artifactRoot "worker-$Database.log"
    if (-not (Test-Path $path)) { return @() }
    @((Get-Content $path | Where-Object { $_ -match "ANALYSIS_PERF.*runId[=: ]+$RunId" } | ForEach-Object { $_.Trim() }))
}

function Get-Plan([string]$Database, [string]$Tenant, [string]$Entity) {
    $sql = "explain (analyze, buffers, format json) select i.id,l.id from business_invoicing.invoice i left join business_invoicing.invoice_line l on l.tenant_id=i.tenant_id and l.legal_entity_id=i.legal_entity_id and l.invoice_id=i.id where i.tenant_id='$Tenant'::uuid and i.legal_entity_id='$Entity'::uuid and i.direction='Receivable' and i.lifecycle_state='Finalized' and i.document_date between date '2026-12-01' and date '2026-12-03' and (i.source_module is null or lower(i.source_module)<>'pos') order by i.document_date,i.id,coalesce(l.sequence,0) limit 501"
    (Invoke-Sql $Database $sql) | ConvertFrom-Json
}

function Write-Checkpoint([object[]]$Results, [string]$State = 'Running', [string]$Failure = $null) {
    $checkpoint = [pscustomobject]@{
        Kind = 'sales-analysis-performance-checkpoint'
        RunId = $run
        Commit = ((& git rev-parse HEAD).Trim())
        GeneratedAtUtc = [DateTimeOffset]::UtcNow
        State = $State
        TemplateDatabase = $TemplateDatabase
        CompletedSizes = @($Results | ForEach-Object Size)
        Results = @($Results)
        Limits = [pscustomobject]@{
            ConfiguredTotalRunFactLimit = $MaxFacts
            Scope = 'All owner facts across all sources and both current/comparison periods in one analysis run.'
            OperatingEnvelope = 'Conservative local disposable workloads only; not production-capacity certification.'
        }
        Failure = $Failure
    }
    $path = Join-Path $artifactRoot "sales-analysis-performance-${run}-checkpoint.json"
    $checkpoint | ConvertTo-Json -Depth 30 | Set-Content $path -Encoding utf8
}

try {
    Assert-TemplateReady
    $ids = Get-Ids
    foreach ($sizeText in ($Sizes -split ',')) {
        $size = [int]$sizeText.Trim(); if ($size -lt 1) { continue }
        $database = "$databasePrefix`_$size"; Assert-Disposable $database
        Invoke-AdminSql "create database $database template $TemplateDatabase" | Out-Null; $created.Add($database)
        Ensure-SalesPermissions $database
        Add-Fixture $database $size $ids.Tenant $ids.Entity $ids.Branch $ids.Party $ids.Product $ids.Uom $ids.Actor
        $counts = (Invoke-Sql $database "select count(*),count(*) filter(where document_date between date '2026-12-01' and date '2026-12-03'),count(*) filter(where document_date between date '2026-11-28' and date '2026-11-30'),count(*) filter(where document_type='CreditNote'),count(*) filter(where source_module is null) from business_invoicing.invoice where document_number like 'SALES05-PERF-$size-%'") -split '\|'
        Start-Runtime $database; $session = New-Session
        $body = (@{ code='sales-intelligence'; legalEntityId=$ids.Entity; fromDate='2026-12-01'; toDate='2026-12-03'; dateBasis='DocumentDate'; pageSize=500 } | ConvertTo-Json -Compress)
        $submitted = Invoke-Request $session 'Post' '/api/v1/analysis/runs' $body "sales05-perf-$run-$size"
        if (-not $submitted.Success) { throw "Sales performance submission failed for ${size}: $($submitted.Status) $($submitted.Content)" }
        $runId = ($submitted.Content | ConvertFrom-Json).runId
        $started = [DateTimeOffset]::UtcNow; $wait = Wait-Run $session $runId; $ended = [DateTimeOffset]::UtcNow
        $control = $null
        if ($size -eq 1000) {
            $parallelA = Invoke-Request $session 'Post' '/api/v1/analysis/runs' $body "sales05-perf-$run-$size-concurrent-a"
            $parallelB = Invoke-Request $session 'Post' '/api/v1/analysis/runs' $body "sales05-perf-$run-$size-concurrent-b"
            $parallelBId = ($parallelB.Content | ConvertFrom-Json).runId
            $cancel = Invoke-Request $session 'Post' "/api/v1/analysis/runs/$parallelBId/cancel"
            $controlA = Wait-Run $session ($parallelA.Content | ConvertFrom-Json).runId
            $controlB = Wait-Run $session $parallelBId
            $control = [pscustomobject]@{ Concurrency=2; FirstStatus=$controlA.Status; SecondStatus=$controlB.Status; CancelHttpStatus=$cancel.Status; CancellationRequested=($cancel.Success -and $cancel.Status -eq 202); SecondRunId=$parallelBId }
        }
        $workload = Get-Workload $database $ids.Tenant $ids.Entity
        $rows.Add([pscustomobject]@{ Size=$size; Database=$database; RunId=$runId; Status=$wait.Status; AcknowledgementMs=$submitted.Milliseconds; CompletionMs=[Math]::Round(($ended-$started).TotalMilliseconds,2); Resources=[pscustomobject]@{ PeakWorkerWorkingSetMiB=$wait.PeakWorkerWorkingSetMiB; PeakWorkerPrivateMiB=$wait.PeakWorkerPrivateMiB; WorkerCpuMs=$wait.WorkerCpuMs }; Counts=[pscustomobject]@{ GeneratedInvoiceDocuments=[int64]$counts[0]; GeneratedCurrentDocuments=[int64]$counts[1]; GeneratedPreviousDocuments=[int64]$counts[2]; GeneratedReturnDocuments=[int64]$counts[3]; GeneratedUnknownOriginDocuments=[int64]$counts[4]; InvoiceDocuments=[int64]$workload.invoiceDocuments; InvoiceLines=[int64]$workload.invoiceLines; PosDocuments=[int64]$workload.posDocuments; PosLines=[int64]$workload.posLines; Facts=([int64]$workload.invoiceLines + [int64]$workload.posLines) }; Workload=$workload; Publication=Get-Summary $database $runId; WorkerPhases=Get-WorkerPhases $database $runId; QueryPlan=Get-Plan $database $ids.Tenant $ids.Entity; Control=$control }); Write-Checkpoint $rows.ToArray()
        $session.Client.Dispose(); Stop-Runtime
        Invoke-Sql $database "select pg_terminate_backend(pid) from pg_stat_activity where datname='$database' and pid<>pg_backend_pid()" | Out-Null
        Invoke-AdminSql "drop database if exists $database" | Out-Null; [void]$created.Remove($database)
    }
    $report = [pscustomobject]@{ Kind='sales-analysis-performance-matrix'; RunId=$run; Commit=((& git rev-parse HEAD).Trim()); GeneratedAtUtc=[DateTimeOffset]::UtcNow; TemplateDatabase=$TemplateDatabase; Sizes=@($rows | ForEach-Object Size); Results=$rows; Limits=@("Configured total-run fact limit: $MaxFacts across all sources and both periods.",'Disposable local PostgreSQL/API/AnalysisWorker only.','This measures Sales owner extraction, aggregation, selection, publication and HTTP acknowledgement/result lifecycle; it is not production-capacity certification.','The source has no durable change marker; read-session population boundary and bounded fingerprint are provenance, not a durable freshness claim.') }
    $path = Join-Path $artifactRoot "sales-analysis-performance-$run.json"; $report | ConvertTo-Json -Depth 30 | Set-Content $path -Encoding utf8
    Write-Checkpoint $rows.ToArray() 'Completed'
    $report | ConvertTo-Json -Depth 8
}
catch {
    Write-Checkpoint $rows.ToArray() 'Failed' $_.Exception.Message
    throw
}
finally {
    Stop-Runtime
    foreach ($database in @($created)) { try { Invoke-AdminSql "drop database if exists $database" | Out-Null } catch { } }
}
