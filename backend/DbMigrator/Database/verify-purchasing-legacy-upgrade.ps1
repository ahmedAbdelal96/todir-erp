[CmdletBinding()]
param(
    [Parameter(Mandatory)][ValidatePattern('^[a-z0-9][a-z0-9-]{2,47}$')][string]$TestId,
    [string]$HistoricalRoot = (Join-Path (Resolve-Path (Join-Path $PSScriptRoot '../../..')).Path 'artifacts/tmp/pre-release-source'),
    [string]$BaselineCommit = 'b037a41e80ced1d8170b6bb0713f5acb0e589635'
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
$repositoryRoot = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../..'))
$historicalRoot = [IO.Path]::GetFullPath($HistoricalRoot)
if (-not (Test-Path -LiteralPath (Join-Path $historicalRoot 'backend/DbMigrator/DbMigrator.csproj') -PathType Leaf)) { throw "Historical pre-P1 source unavailable: $historicalRoot" }
$containerName = $env:TODIR_ACCEPTANCE_CONTAINER
$databaseName = $env:TODIR_ACCEPTANCE_DATABASE
$adminConnection = $env:TODIR_P04_ADMIN_CONNECTION
if ([string]::IsNullOrWhiteSpace($containerName) -or [string]::IsNullOrWhiteSpace($databaseName) -or
    [string]::IsNullOrWhiteSpace($adminConnection) -or $env:TODIR_ACCEPTANCE_DISPOSABLE -ne 'true') {
    throw 'Run this upgrade inside the owned disposable PostgreSQL acceptance wrapper.'
}
$connectionParts = @{}
foreach ($part in ($adminConnection -split ';')) { if ($part -match '^\s*(?<key>[^=]+)\s*=\s*(?<value>.*)\s*$') { $connectionParts[$matches.key.Trim().ToLowerInvariant()] = $matches.value.Trim() } }
$databasePassword = $connectionParts['password']
if ([string]::IsNullOrWhiteSpace($databasePassword)) { throw 'Disposable administrator password was not resolved.' }
$evidenceDirectory = Join-Path $repositoryRoot "artifacts/test-results/eoe-p101/$TestId"
$null = New-Item -ItemType Directory -Path $evidenceDirectory -Force
$fixtureId = [Guid]::Parse('8dfb3e13-d159-4f80-aefc-930a0b76cb15')

function Invoke-DatabaseSql([string]$Sql) {
    $output = @(& docker exec -e "PGPASSWORD=$databasePassword" $containerName psql -h 127.0.0.1 -U postgres -d $databaseName -v ON_ERROR_STOP=1 -Atqc $Sql 2>&1)
    if ($LASTEXITCODE -ne 0) { throw "Disposable upgrade SQL failed: $($output -join ' ')" }
    return $output
}

function Invoke-Migrator([string]$Root, [string[]]$Arguments) {
    $previousRoot = $env:TODIR_REPOSITORY_ROOT
    $env:TODIR_REPOSITORY_ROOT = $Root
    Push-Location $Root
    try {
        $runProperties = if ($Root -eq $historicalRoot) { @('-p:NuGetAudit=false', '-p:WarningsNotAsErrors=NU1903') } else { @() }
        & dotnet run --project (Join-Path $Root 'backend/DbMigrator/DbMigrator.csproj') -c Release @runProperties -- @Arguments
        if ($LASTEXITCODE -ne 0) { throw "Migrator failed from '$Root' with exit $LASTEXITCODE." }
    } finally { Pop-Location; $env:TODIR_REPOSITORY_ROOT = $previousRoot }
}

$previousTestId = $env:TODIR_ACCEPTANCE_TEST_ID
$env:TODIR_ACCEPTANCE_TEST_ID = $TestId
try {
    Invoke-Migrator $historicalRoot @('--seed', 'development')
    $baselineHistory = [int]((Invoke-DatabaseSql 'select count(*) from platform_migration.applied_script') | Select-Object -Last 1)
    if ($baselineHistory -ne 325) { throw "Expected 325 prior applied scripts, found $baselineHistory." }
    $fixtureSql = @"
do `$`$
declare t uuid; e uuid; actor uuid; supplier uuid;
begin
  select id into t from platform.tenant where id=(select tenant_id from platform.identity where email='admin@atlas.com' limit 1);
  select id into e from platform.legal_entity where tenant_id=t order by created_at limit 1;
  select id into actor from platform.identity where tenant_id=t and email='admin@atlas.com' limit 1;
  select id into supplier from foundation_directory.party where tenant_id=t and party_type='Organization' and status='Active' order by created_at limit 1;
  if t is null or e is null or actor is null or supplier is null then raise exception 'Pre-P1 seed fixture is incomplete'; end if;
  insert into business_purchasing.purchase_requisition(tenant_id,legal_entity_id,id,supplier_party_id,currency_code,requested_date,state,approval_state,total_amount,row_version,created_by,created_at,updated_at)
  values(t,e,'$fixtureId',supplier,'EGP',current_date,'PendingApproval','Pending',50,2,actor,now()-interval '30 days',now()-interval '30 days');
  insert into business_purchasing.purchase_requisition_line(tenant_id,legal_entity_id,requisition_id,id,sequence,unit_code,description,requested_quantity,unit_price,created_at)
  values(t,e,'$fixtureId',gen_random_uuid(),1,'EA','Pre-P1 historical requisition',1,50,now()-interval '30 days');
  insert into business_purchasing.purchase_requisition_state_history(tenant_id,legal_entity_id,requisition_id,id,from_state,to_state,reason,actor_id,created_at)
  values(t,e,'$fixtureId',gen_random_uuid(),'Draft','PendingApproval','Historical request submitted before Platform approval integration',actor,now()-interval '30 days');
end `$`$;
"@
    $null = Invoke-DatabaseSql $fixtureSql
    Invoke-Migrator $repositoryRoot @('--no-seed')
    Invoke-Migrator $repositoryRoot @('--no-seed')
    $verificationSql = @"
select (select count(*) from business_purchasing.purchase_requisition where id='$fixtureId' and state='PendingApproval' and approval_state='Pending' and approval_request_id is null and row_version=2) || '|' ||
       (select count(*) from business_purchasing.purchase_requisition_state_history where requisition_id='$fixtureId') || '|' ||
       (select count(*) from platform.approval_request where owner_entity_id='$fixtureId') || '|' ||
       (select count(*) from platform_migration.applied_script);
"@
    $verification = ((Invoke-DatabaseSql $verificationSql) -join '').Trim()
    if ($verification -ne '1|1|0|360') { throw "Historical upgrade preservation mismatch: expected 1|1|0|360; found '$verification'." }
    $result = [ordered]@{
        result = 'PASS'; baselineCommit = $BaselineCommit; baselineHistoryCount = $baselineHistory
        currentOrderedMigrationCount = 359; finalHistoryCount = 360; repeatedCurrentMigrator = 'PASS'
        legacyRequisitionId = $fixtureId; legacyRequester = 'admin@atlas.com (actual seeded identity)'; verification = $verification
    }
    $resultPath = Join-Path $evidenceDirectory 'upgrade-result.json'
    [IO.File]::WriteAllText($resultPath, ($result | ConvertTo-Json -Depth 5), [Text.UTF8Encoding]::new($false))
    Write-Output "P0-R1-to-current upgrade PASS. Evidence: $resultPath"
} finally { $env:TODIR_ACCEPTANCE_TEST_ID = $previousTestId }
