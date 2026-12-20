$ErrorActionPreference = 'Stop'

$repositoryRoot = [System.IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..\..\..'))
$environmentFile = Join-Path $repositoryRoot '.env'
if (-not (Test-Path -LiteralPath $environmentFile -PathType Leaf)) {
    throw 'The ignored repository .env file is required for canonical Development migration configuration.'
}

$localConfiguration = @{}
foreach ($line in Get-Content -LiteralPath $environmentFile) {
    if ($line -match '^([A-Za-z_][A-Za-z0-9_]*)=(.*)$') {
        $localConfiguration[$matches[1]] = $matches[2]
    }
}

$volumeName = $localConfiguration['TODIR_DEV_POSTGRES_VOLUME']
$adminPassword = $localConfiguration['TODIR_DEV_POSTGRES_ADMIN_PASSWORD']
if ([string]::IsNullOrWhiteSpace($volumeName) -or [string]::IsNullOrWhiteSpace($adminPassword)) {
    throw 'Set TODIR_DEV_POSTGRES_VOLUME and TODIR_DEV_POSTGRES_ADMIN_PASSWORD in ignored .env.'
}

$containerName = 'compose-postgres-1'
$mountJson = & docker inspect $containerName --format '{{json .Mounts}}'
if ($LASTEXITCODE -ne 0) { throw 'The existing TODIR PostgreSQL container was not found; no replacement was created.' }
$mounts = @($mountJson | ConvertFrom-Json)
$dataMounts = @($mounts | Where-Object { $_.Destination -eq '/var/lib/postgresql' })
if ($dataMounts.Count -ne 1 -or $dataMounts[0].Type -ne 'volume' -or $dataMounts[0].Name -ne $volumeName) {
    throw 'The existing PostgreSQL data mount does not match TODIR_DEV_POSTGRES_VOLUME; no service was started and no data was moved.'
}

$containerState = (& docker inspect $containerName --format '{{.State.Status}}').Trim()
if ($LASTEXITCODE -ne 0) { throw 'Could not inspect the existing PostgreSQL container state.' }
if ($containerState -ne 'running') {
    if ($containerState -notin @('created', 'exited')) { throw "PostgreSQL container state '$containerState' is not safe for automatic startup." }
    & docker start $containerName | Out-Null
    if ($LASTEXITCODE -ne 0) { throw 'Docker could not start the existing TODIR PostgreSQL container.' }
}

$ready = $false
for ($attempt = 0; $attempt -lt 30; $attempt++) {
    if (Test-NetConnection -ComputerName '127.0.0.1' -Port 15432 -InformationLevel Quiet -WarningAction SilentlyContinue) {
        $ready = $true
        break
    }
    Start-Sleep -Seconds 1
}
if (-not $ready) { throw 'The existing TODIR PostgreSQL service did not become available on 127.0.0.1:15432.' }

$connectionBuilder = [System.Data.Common.DbConnectionStringBuilder]::new()
$connectionBuilder['Host'] = '127.0.0.1'
$connectionBuilder['Port'] = 15432
$connectionBuilder['Database'] = 'todir'
$connectionBuilder['Username'] = 'postgres'
$connectionBuilder['Password'] = $adminPassword
$env:TODIR_MIGRATOR_CONNECTION = $connectionBuilder.ConnectionString
$env:TODIR_REPOSITORY_ROOT = $repositoryRoot

Set-Location -LiteralPath $repositoryRoot
$project = Join-Path $repositoryRoot 'backend/DbMigrator/DbMigrator.csproj'
& dotnet run --project $project --no-restore -- --preflight-development
if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }

& dotnet run --project $project --no-build
exit $LASTEXITCODE
