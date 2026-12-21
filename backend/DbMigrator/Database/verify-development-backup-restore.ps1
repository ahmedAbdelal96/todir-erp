[CmdletBinding()]
param(
    [ValidatePattern('^[a-z0-9][a-z0-9-]{2,47}$')]
    [string]$TestId = ('p7-backup-' + [Guid]::NewGuid().ToString('N').Substring(0, 12))
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
$repositoryRoot = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../..'))
$artifactRoot = [IO.Path]::GetFullPath((Join-Path $repositoryRoot 'artifacts/test-results/eoe-p7'))
$artifactDirectory = [IO.Path]::GetFullPath((Join-Path $artifactRoot $TestId))
$allowedPrefix = $artifactRoot.TrimEnd([IO.Path]::DirectorySeparatorChar) + [IO.Path]::DirectorySeparatorChar
if (-not $artifactDirectory.StartsWith($allowedPrefix, [StringComparison]::OrdinalIgnoreCase)) { throw 'Backup evidence path escaped the P7 test-results directory.' }
if (Test-Path -LiteralPath $artifactDirectory) { throw "Refusing to reuse existing P7 evidence directory: $artifactDirectory" }
New-Item -ItemType Directory -Path $artifactDirectory -Force | Out-Null

$backupPath = Join-Path $artifactDirectory 'canonical-development.dump.enc'
$evidencePath = Join-Path $artifactDirectory 'restore-verification.json'
$manifestPath = "$backupPath.manifest.json"
$countsSql = "select (select count(*) from platform.tenant)||'|'||(select count(*) from platform_migration.applied_script)||'|'||(select count(*) from business_purchasing.purchase_order)||'|'||(select count(*) from business_invoicing.invoice)||'|'||(select count(*) from business_support.support_case)||'|'||(select count(*) from business_projects.project);"
$keyBytes = [byte[]]::new(32)
[Security.Cryptography.RandomNumberGenerator]::Fill($keyBytes)
$key = [Convert]::ToBase64String($keyBytes)
$keyBytes = $null
$previousKey = $env:TODIR_BACKUP_ENCRYPTION_KEY

try {
    $env:TODIR_BACKUP_ENCRYPTION_KEY = $key
    & (Join-Path $PSScriptRoot 'disposable-postgres-acceptance.ps1') -TestId $TestId -SkipMigration -Acceptance {
        $sourceCounts = (& docker exec compose-postgres-1 psql -U postgres -d todir -At -c $countsSql).Trim()
        if ($LASTEXITCODE -ne 0) { throw 'Could not read canonical Development business-integrity counts.' }

        & (Join-Path $PSScriptRoot 'backup.ps1') -Container compose-postgres-1 -Database todir -OutputPath $backupPath -RequireEncryption -EncryptionKeyBase64 $env:TODIR_BACKUP_ENCRYPTION_KEY | Out-Null
        if ($LASTEXITCODE -ne 0) { throw 'Encrypted canonical Development backup failed.' }

        $restoreDatabase = 'recovery_verify_' + [Guid]::NewGuid().ToString('N')
        & (Join-Path $PSScriptRoot 'restore-verify.ps1') -Container $env:TODIR_ACCEPTANCE_CONTAINER -Database todir -BackupPath $backupPath -AllowDisposableRestore -AllowCanonicalDevelopmentSource -RestoreDatabase $restoreDatabase -EncryptionKeyBase64 $env:TODIR_BACKUP_ENCRYPTION_KEY -KeepDatabase -EvidencePath $evidencePath | Out-Null
        if ($LASTEXITCODE -ne 0) { throw 'Isolated encrypted Development restore verification failed.' }

        $restoredCounts = (& docker exec $env:TODIR_ACCEPTANCE_CONTAINER psql -U postgres -d $restoreDatabase -At -c $countsSql).Trim()
        if ($LASTEXITCODE -ne 0 -or $restoredCounts -ne $sourceCounts) { throw "Restored business counts differ from the canonical source. Source=$sourceCounts Restored=$restoredCounts" }

        # Recreate only the disposable cluster's runtime login. The archive
        # carries database ACLs; cluster credentials are provisioned separately.
        $runtimePassword = $env:TODIR_RUNTIME_PASSWORD
        if ([string]::IsNullOrWhiteSpace($runtimePassword)) {
            $runtimePassword = [Convert]::ToHexString([Security.Cryptography.RandomNumberGenerator]::GetBytes(32)).ToLowerInvariant()
        }
        $runtimeRoleSql = "alter role erp_app login nosuperuser nocreatedb nocreaterole noinherit noreplication nobypassrls password '$runtimePassword';"
        $runtimeRoleSql | & docker exec -i $env:TODIR_ACCEPTANCE_CONTAINER psql -U postgres -d postgres -v ON_ERROR_STOP=1 -q
        if ($LASTEXITCODE -ne 0) { throw 'Could not provision the disposable restored database runtime login.' }

        $tenantId = (& docker exec $env:TODIR_ACCEPTANCE_CONTAINER psql -U postgres -d $restoreDatabase -At -c 'select id from platform.tenant order by id limit 1').Trim()
        if ($LASTEXITCODE -ne 0 -or $tenantId -notmatch '^[0-9a-f-]{36}$') { throw 'Could not select a restored tenant for the scoped runtime permission check.' }
        $inspection = ((& docker inspect $env:TODIR_ACCEPTANCE_CONTAINER --format '{{json .NetworkSettings.Ports}}') -join '') | ConvertFrom-Json
        $postgresPort = [int]$inspection.'5432/tcp'[0].HostPort
        $runtimeRead = (& docker exec -e "PGPASSWORD=$runtimePassword" $env:TODIR_ACCEPTANCE_CONTAINER psql -qAt -h 127.0.0.1 -U erp_app -d $restoreDatabase -v ON_ERROR_STOP=1 -c "begin; set local app.tenant_id='$tenantId'; select current_user||'|'||count(*) from platform.tenant where id='$tenantId'; rollback;").Trim()
        if ($LASTEXITCODE -ne 0 -or $runtimeRead -ne 'erp_app|1') { throw 'The restored runtime role could not authenticate and read its tenant through restored ACLs and RLS.' }

        $previousDatabaseConnection = $env:TODIR_DATABASE_CONNECTION
        $apiProcess = $null
        $apiStdout = Join-Path $artifactDirectory 'restored-api.stdout.log'
        $apiStderr = Join-Path $artifactDirectory 'restored-api.stderr.log'
        try {
            $env:TODIR_DATABASE_CONNECTION = "Host=127.0.0.1;Port=$postgresPort;Database=$restoreDatabase;Username=erp_app;Password=$runtimePassword"
            $apiDll = Join-Path $repositoryRoot 'backend/Api/bin/Release/net10.0/Api.dll'
            if (-not (Test-Path -LiteralPath $apiDll -PathType Leaf)) { throw 'The existing Release API build is missing for restored-database readiness verification.' }
            $listener = [Net.Sockets.TcpListener]::new([Net.IPAddress]::Loopback, 0)
            $listener.Start(); $apiPort = ([Net.IPEndPoint]$listener.LocalEndpoint).Port; $listener.Stop()
            $apiUrl = "http://127.0.0.1:$apiPort"
            $apiProcess = Start-Process -FilePath 'dotnet' -ArgumentList @($apiDll, '--urls', $apiUrl, '--environment', 'Development') -WorkingDirectory (Join-Path $repositoryRoot 'backend') -WindowStyle Hidden -PassThru -RedirectStandardOutput $apiStdout -RedirectStandardError $apiStderr
            $ready = $false
            for ($attempt = 0; $attempt -lt 60; $attempt++) {
                if ($apiProcess.HasExited) { break }
                try {
                    $response = Invoke-WebRequest -Uri "$apiUrl/health/ready" -TimeoutSec 2
                    if ($response.StatusCode -eq 200) { $ready = $true; break }
                } catch { }
                Start-Sleep -Milliseconds 500
            }
            if (-not $ready) { throw 'Release API did not become ready against the restored database with the runtime role.' }
        }
        finally {
            if ($null -ne $apiProcess -and -not $apiProcess.HasExited) {
                Stop-Process -Id $apiProcess.Id -Force
                $apiProcess.WaitForExit()
            }
            $env:TODIR_DATABASE_CONNECTION = $previousDatabaseConnection
        }

        & docker exec $env:TODIR_ACCEPTANCE_CONTAINER dropdb -U postgres $restoreDatabase | Out-Null
        if ($LASTEXITCODE -ne 0) { throw 'Could not remove the exact test-owned restore database.' }
        $exists = (& docker exec $env:TODIR_ACCEPTANCE_CONTAINER psql -U postgres -d postgres -At -c "select exists(select 1 from pg_database where datname='$restoreDatabase');").Trim()
        if ($LASTEXITCODE -ne 0 -or $exists -ne 'f') { throw 'The isolated restored database remains after cleanup.' }

        $evidence = Get-Content -Raw -LiteralPath $evidencePath | ConvertFrom-Json
        $evidence | Add-Member -NotePropertyName ownerCounts -NotePropertyValue $sourceCounts
        $evidence | Add-Member -NotePropertyName ownerCountsMatched -NotePropertyValue $true
        $evidence | Add-Member -NotePropertyName applicationRecovery -NotePropertyValue ([ordered]@{ status = 'verified'; runtimeRole = 'erp_app'; loginAndScopedTenantRead = $true; apiReadyStatus = 200; apiStopped = $true })
        $evidence | ConvertTo-Json -Depth 5 | Set-Content -LiteralPath $evidencePath -Encoding UTF8
        Write-Output "Encrypted Development backup and isolated restore passed. Tenant|migration|PO|invoice|Support|project counts matched: $sourceCounts."
    }
}
finally {
    if (Test-Path -LiteralPath $backupPath) { Remove-Item -LiteralPath $backupPath -Force }
    if (Test-Path -LiteralPath $manifestPath) { Remove-Item -LiteralPath $manifestPath -Force }
    $markerPath = Join-Path $artifactDirectory '.todir-backup-repository'
    if (Test-Path -LiteralPath $markerPath) { Remove-Item -LiteralPath $markerPath -Force }
    if (Test-Path -LiteralPath $artifactDirectory) {
        $remainingEvidence = @(Get-ChildItem -LiteralPath $artifactDirectory -Force)
        if ($remainingEvidence.Count -eq 0) { Remove-Item -LiteralPath $artifactDirectory -Force }
    }
    $env:TODIR_BACKUP_ENCRYPTION_KEY = $previousKey
    $key = $null
}
