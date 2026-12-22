[CmdletBinding()]
param(
    [Parameter(Mandatory)][ValidateSet('Capture', 'Compare')][string]$Mode,
    [Parameter(Mandatory)][Guid]$TenantId,
    [Parameter(Mandatory)][string]$Bucket,
    [Parameter(Mandatory)][string]$OutputPath,
    [string]$ExpectedManifestPath,
    [string]$SourceDatabase,
    [switch]$IsolatedRecoveryTarget,
    [ValidateRange(1, 10000)][int]$MaximumObjects = 1000
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot 'file-recovery-verification.helpers.ps1')

function Invoke-CapturedNative {
    param([Parameter(Mandatory)][string]$Executable, [Parameter(Mandatory)][string[]]$Arguments)
    $start = [Diagnostics.ProcessStartInfo]::new()
    $start.FileName = $Executable
    $start.UseShellExecute = $false
    $start.RedirectStandardOutput = $true
    $start.RedirectStandardError = $true
    foreach ($argument in $Arguments) { [void]$start.ArgumentList.Add($argument) }
    $process = [Diagnostics.Process]::new()
    $process.StartInfo = $start
    try {
        if (-not $process.Start()) { throw "Could not start '$Executable'." }
        $stderrTask = $process.StandardError.ReadToEndAsync()
        $stdout = $process.StandardOutput.ReadToEnd()
        $process.WaitForExit()
        if ($process.ExitCode -ne 0) { throw "Command failed: $([IO.Path]::GetFileName($Executable)) exit $($process.ExitCode)." }
        return $stdout
    }
    finally { $process.Dispose() }
}

function Get-DatabaseFileReferences {
    $psql = (Get-Command psql -ErrorAction Stop).Source
    foreach ($name in @('PGHOST', 'PGPORT', 'PGDATABASE', 'PGUSER', 'PGPASSFILE')) {
        if ([string]::IsNullOrWhiteSpace([Environment]::GetEnvironmentVariable($name))) { throw "Required PostgreSQL environment variable '$name' is not set." }
    }
    if ($env:PGUSER -ne 'erp_app') { throw 'Reference inventory must use the least-privilege erp_app runtime identity.' }
    if (-not (Test-Path -LiteralPath $env:PGPASSFILE -PathType Leaf)) { throw 'PGPASSFILE does not name an existing protected credential file.' }
    if ([string]::IsNullOrWhiteSpace($env:PGSSLMODE)) { throw 'Set PGSSLMODE to verify-full for a remote recovery environment.' }
    if ($env:PGHOST -notin @('127.0.0.1', 'localhost', '::1') -and $env:PGSSLMODE -notin @('verify-full', 'verify-ca')) { throw 'Remote database inventory requires PostgreSQL TLS certificate verification.' }
    $database = $env:PGDATABASE
    [void](Assert-RecoveryDatabaseTarget -DatabaseName $database -SourceDatabaseName $SourceDatabase -IsolatedRecoveryTarget:$IsolatedRecoveryTarget)
    if ($IsolatedRecoveryTarget -and $database -notmatch '^recovery_verify_[a-z0-9_]{1,40}$') { throw 'Refusing a non-disposable recovery target.' }
    $tenant = $TenantId.ToString('D')
    $referenceLimit = $MaximumObjects + 1
    $sql = "begin; set local app.tenant_id = '$tenant'; select coalesce(json_agg(json_build_object('fileRef',f.id::text,'tenantId',f.tenant_id::text,'ownerModule',f.owner_module,'ownerEntityType',f.owner_entity_type,'ownerEntityId',f.owner_entity_id::text,'objectKey',f.object_key,'sizeBytes',f.size::text,'sha256',f.sha256,'status',f.status) order by f.id), '[]'::json)::text from (select id,tenant_id,owner_module,owner_entity_type,owner_entity_id,object_key,size,sha256,status from platform.file_record where tenant_id='$tenant' order by id limit $referenceLimit) f; commit;"
    $output = Invoke-CapturedNative -Executable $psql -Arguments @('-X', '-qAt', '-v', 'ON_ERROR_STOP=1', '-c', $sql)
    $jsonLine = @($output -split "`r?`n" | Where-Object { -not [string]::IsNullOrWhiteSpace($_) } | Select-Object -Last 1)
    if ($jsonLine.Count -ne 1) { throw 'PostgreSQL did not return one file-reference inventory.' }
    $references = @($jsonLine[0] | ConvertFrom-Json)
    if ($references.Count -gt $MaximumObjects) { throw "Tenant file-reference inventory exceeds the configured bound of $MaximumObjects; raise the explicit bound after resource review." }
    return $references
}

function Get-ProviderObjectInventory {
    $aws = (Get-Command aws -ErrorAction Stop).Source
    if ($env:AWS_ENDPOINT_URL_S3) {
        $endpoint = [Uri]$env:AWS_ENDPOINT_URL_S3
        if ($endpoint.Scheme -ne 'https') { throw 'Object inventory requires HTTPS when a custom S3 endpoint is configured.' }
    }
    $prefix = "tenant/$($TenantId.ToString('D'))/"
    $listingText = Invoke-CapturedNative -Executable $aws -Arguments @('s3api', 'list-objects-v2', '--bucket', $Bucket, '--prefix', $prefix, '--max-items', ($MaximumObjects + 1).ToString([Globalization.CultureInfo]::InvariantCulture), '--output', 'json')
    $listing = $listingText | ConvertFrom-Json
    if ($null -ne $listing.PSObject.Properties['NextToken'] -and $null -ne $listing.NextToken) { throw "Tenant object inventory exceeds the configured bound of $MaximumObjects; raise the explicit bound after resource review." }
    $contents = if ($null -ne $listing.PSObject.Properties['Contents']) { @($listing.Contents) } else { @() }
    if ($contents.Count -gt $MaximumObjects) { throw "Tenant object inventory exceeds the configured bound of $MaximumObjects." }
    $objects = [Collections.Generic.List[object]]::new()
    foreach ($entry in $contents) {
        $key = [string]$entry.Key
        if (-not $key.StartsWith($prefix, [StringComparison]::Ordinal)) { throw 'Provider returned an object outside the requested tenant prefix.' }
        $source = [Diagnostics.ProcessStartInfo]::new()
        $source.FileName = $aws
        $source.UseShellExecute = $false
        $source.RedirectStandardOutput = $true
        $source.RedirectStandardError = $true
        foreach ($argument in @('s3', 'cp', "s3://$Bucket/$key", '-', '--only-show-errors')) { [void]$source.ArgumentList.Add($argument) }
        $process = [Diagnostics.Process]::new()
        $process.StartInfo = $source
        $hash = [Security.Cryptography.IncrementalHash]::CreateHash([Security.Cryptography.HashAlgorithmName]::SHA256)
        try {
            if (-not $process.Start()) { throw 'Could not start the S3 object reader.' }
            $stderrTask = $process.StandardError.ReadToEndAsync()
            $stream = $process.StandardOutput.BaseStream
            $buffer = [byte[]]::new(65536)
            $size = 0L
            while (($read = $stream.Read($buffer, 0, $buffer.Length)) -gt 0) {
                $hash.AppendData($buffer, 0, $read)
                $size += $read
            }
            $process.WaitForExit()
            if ($process.ExitCode -ne 0) { throw "S3 object read failed for a tenant-scoped object (exit $($process.ExitCode))." }
            $digest = [Convert]::ToHexString($hash.GetHashAndReset()).ToLowerInvariant()
            $objects.Add([pscustomobject]@{ key = $key; sizeBytes = $size; sha256 = $digest })
        }
        finally { $hash.Dispose(); $process.Dispose() }
    }
    return @($objects)
}

if ($Mode -eq 'Compare' -and [string]::IsNullOrWhiteSpace($ExpectedManifestPath)) { throw '-ExpectedManifestPath is required in Compare mode.' }
if ($Mode -eq 'Compare' -and -not $IsolatedRecoveryTarget) { throw 'Compare mode requires -IsolatedRecoveryTarget.' }
if ([string]::IsNullOrWhiteSpace($SourceDatabase)) { throw '-SourceDatabase is required so source and target cannot be confused.' }
if ($Bucket -notmatch '^[a-z0-9][a-z0-9.-]{1,61}[a-z0-9]$') { throw 'Bucket name is invalid.' }
$resolvedOutput = [IO.Path]::GetFullPath($OutputPath)
$artifactsRoot = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..\..\..\artifacts')) + [IO.Path]::DirectorySeparatorChar
if (-not $resolvedOutput.StartsWith($artifactsRoot, [StringComparison]::OrdinalIgnoreCase)) { throw 'OutputPath must remain under repository artifacts.' }
if (Test-Path -LiteralPath $resolvedOutput) { throw 'Refusing to overwrite existing recovery evidence.' }

$database = $env:PGDATABASE
$references = @(Get-DatabaseFileReferences)
$objects = @(Get-ProviderObjectInventory)
$inventoryCheck = Compare-FileRecoveryInventory -TenantId $TenantId -References $references -Objects $objects
$manifest = [ordered]@{
    schemaVersion = 1
    capturedAtUtc = [DateTimeOffset]::UtcNow.ToString('O')
    tenantId = $TenantId.ToString('D')
    database = $database
    sourceDatabase = $SourceDatabase
    bucket = $Bucket
    isolatedRecoveryTarget = [bool]$IsolatedRecoveryTarget
    references = $references
    objects = $objects
    inventoryCheck = $inventoryCheck
}

$comparison = $null
if ($Mode -eq 'Compare') {
    $expectedDocument = Get-Content -Raw -LiteralPath (Resolve-Path -LiteralPath $ExpectedManifestPath) | ConvertFrom-Json
    $expected = if ($null -ne $expectedDocument.PSObject.Properties['manifest']) { $expectedDocument.manifest } else { $expectedDocument }
    if ($null -ne $expectedDocument.PSObject.Properties['status'] -and [string]$expectedDocument.status -ne 'verified') { throw 'Expected source recovery evidence is not marked verified.' }
    if ($null -ne $expected.PSObject.Properties['inventoryCheck'] -and -not [bool]$expected.inventoryCheck.Passed) { throw 'Expected source file/object inventory did not pass integrity checks.' }
    $comparison = Compare-FileRecoveryManifests -Expected $expected -Actual ([pscustomobject]$manifest)
}
$result = [ordered]@{ status = if (($inventoryCheck.Passed -and ($null -eq $comparison -or $comparison.Passed))) { 'verified' } else { 'failed' }; comparison = $comparison; manifest = $manifest }
New-Item -ItemType Directory -Force -Path (Split-Path -Parent $resolvedOutput) | Out-Null
$result | ConvertTo-Json -Depth 12 | Set-Content -LiteralPath $resolvedOutput -Encoding UTF8
if ($result.status -ne 'verified') { throw "File recovery reference verification failed. Sanitized evidence: $resolvedOutput" }
Write-Output "Verified file recovery evidence: $resolvedOutput"
