Set-StrictMode -Version Latest

function Assert-RecoveryDatabaseTarget {
    param(
        [Parameter(Mandatory)][string]$DatabaseName,
        [Parameter(Mandatory)][string]$SourceDatabaseName,
        [switch]$IsolatedRecoveryTarget
    )

    if ($IsolatedRecoveryTarget) {
        if ($DatabaseName -notmatch '^recovery_verify_[a-f0-9]{8,40}$') {
            throw 'An isolated attachment verification target must use recovery_verify_<unique>.'
        }
        if ($DatabaseName -eq $SourceDatabaseName) { throw 'Recovery source and target databases must differ.' }
        return $true
    }

    if ([string]::IsNullOrWhiteSpace($DatabaseName)) { throw 'A database name is required.' }
    return $false
}

function Compare-FileRecoveryInventory {
    param(
        [Parameter(Mandatory)][Guid]$TenantId,
        [Parameter(Mandatory)][AllowEmptyCollection()][object[]]$References,
        [Parameter(Mandatory)][AllowEmptyCollection()][object[]]$Objects
    )

    $prefix = "tenant/$($TenantId.ToString('D'))/"
    $invalidReferences = [Collections.Generic.List[string]]::new()
    $unresolved = @($References | Where-Object { [string]$_.status -notin @('Ready', 'Rejected') })
    $ready = @($References | Where-Object { [string]$_.status -eq 'Ready' })
    $expectedByKey = @{}

    foreach ($reference in $ready) {
        $key = [string]$reference.objectKey
        $hash = [string]$reference.sha256
        $size = 0L
        if ([string]$reference.tenantId -ne $TenantId.ToString('D')) { $invalidReferences.Add('tenant_mismatch'); continue }
        if (-not $key.StartsWith($prefix, [StringComparison]::Ordinal) -or $key.Contains('..')) { $invalidReferences.Add('object_scope_invalid'); continue }
        if ($expectedByKey.ContainsKey($key)) { $invalidReferences.Add('duplicate_object_reference'); continue }
        if ($hash -notmatch '^[a-fA-F0-9]{64}$') { $invalidReferences.Add('sha256_invalid'); continue }
        if (-not [long]::TryParse([string]$reference.sizeBytes, [ref]$size) -or $size -lt 0) { $invalidReferences.Add('size_invalid'); continue }
        $expectedByKey[$key] = [pscustomobject]@{ Sha256 = $hash.ToLowerInvariant(); SizeBytes = $size }
    }

    $actualByKey = @{}
    foreach ($object in $Objects) {
        $key = [string]$object.key
        $hash = [string]$object.sha256
        $size = 0L
        if (-not $key.StartsWith($prefix, [StringComparison]::Ordinal) -or $key.Contains('..')) { $invalidReferences.Add('object_scope_invalid'); continue }
        if ($actualByKey.ContainsKey($key)) { $invalidReferences.Add('duplicate_object_inventory_entry'); continue }
        if ($hash -notmatch '^[a-fA-F0-9]{64}$' -or -not [long]::TryParse([string]$object.sizeBytes, [ref]$size) -or $size -lt 0) { $invalidReferences.Add('object_digest_invalid'); continue }
        $actualByKey[$key] = [pscustomobject]@{ Sha256 = $hash.ToLowerInvariant(); SizeBytes = $size }
    }

    $missing = @($expectedByKey.Keys | Where-Object { -not $actualByKey.ContainsKey($_) } | Sort-Object)
    $extra = @($actualByKey.Keys | Where-Object { -not $expectedByKey.ContainsKey($_) } | Sort-Object)
    $checksumMismatch = [Collections.Generic.List[string]]::new()
    $sizeMismatch = [Collections.Generic.List[string]]::new()
    foreach ($key in $expectedByKey.Keys) {
        if (-not $actualByKey.ContainsKey($key)) { continue }
        if ($expectedByKey[$key].Sha256 -ne $actualByKey[$key].Sha256) { $checksumMismatch.Add($key) }
        if ($expectedByKey[$key].SizeBytes -ne $actualByKey[$key].SizeBytes) { $sizeMismatch.Add($key) }
    }

    $passed = $invalidReferences.Count -eq 0 -and $unresolved.Count -eq 0 -and $missing.Count -eq 0 -and $extra.Count -eq 0 -and $checksumMismatch.Count -eq 0 -and $sizeMismatch.Count -eq 0
    [pscustomobject]@{
        Passed = $passed
        TenantId = $TenantId.ToString('D')
        ReadyReferenceCount = $ready.Count
        InventoryObjectCount = $Objects.Count
        UnresolvedFileCount = $unresolved.Count
        InvalidReferenceReasons = @($invalidReferences | Sort-Object -Unique)
        MissingObjectKeys = $missing
        ExtraObjectKeys = $extra
        ChecksumMismatchKeys = @($checksumMismatch | Sort-Object)
        SizeMismatchKeys = @($sizeMismatch | Sort-Object)
    }
}

function Compare-FileRecoveryManifests {
    param(
        [Parameter(Mandatory)][object]$Expected,
        [Parameter(Mandatory)][object]$Actual
    )

    if ([int]$Expected.schemaVersion -ne 1 -or [int]$Actual.schemaVersion -ne 1) { throw 'Unsupported recovery manifest schema.' }
    if ([string]$Expected.tenantId -ne [string]$Actual.tenantId) { throw 'Source and target manifest tenant scope differs.' }
    if ([string]$Expected.database -eq [string]$Actual.database) { throw 'Source and recovery target databases must differ.' }
    if ([string]$Expected.bucket -eq [string]$Actual.bucket) { throw 'Source and recovery target buckets must differ.' }
    if ([string]$Actual.isolatedRecoveryTarget -ne 'true') { throw 'The actual manifest is not marked as an isolated recovery target.' }

    $expectedReferences = @($Expected.references | Sort-Object fileRef)
    $actualReferences = @($Actual.references | Sort-Object fileRef)
    $referenceMismatch = @()
    if ($expectedReferences.Count -ne $actualReferences.Count) {
        $referenceMismatch += 'reference_count'
    }
    else {
        for ($index = 0; $index -lt $expectedReferences.Count; $index++) {
            $left = $expectedReferences[$index]
            $right = $actualReferences[$index]
            foreach ($property in @('fileRef', 'tenantId', 'ownerModule', 'ownerEntityType', 'ownerEntityId', 'objectKey', 'sizeBytes', 'sha256', 'status')) {
                if ([string]$left.$property -cne [string]$right.$property) { $referenceMismatch += "$($left.fileRef):$property" }
            }
        }
    }

    $inventory = Compare-FileRecoveryInventory -TenantId ([Guid]$Expected.tenantId) -References @($Expected.references) -Objects @($Actual.objects)
    [pscustomobject]@{
        Passed = $inventory.Passed -and $referenceMismatch.Count -eq 0
        TenantId = [string]$Expected.tenantId
        SourceDatabase = [string]$Expected.database
        RecoveryDatabase = [string]$Actual.database
        ReferenceMismatchReasons = @($referenceMismatch | Sort-Object -Unique)
        Inventory = $inventory
    }
}

function Assert-MixedWorkloadProfile {
    param(
        [Parameter(Mandatory)][int]$RequestsPerOperation,
        [Parameter(Mandatory)][int[]]$ConcurrencyLevels,
        [Parameter(Mandatory)][int]$DurationSeconds,
        [Parameter(Mandatory)][string[]]$RequiredOwners,
        [Parameter(Mandatory)][string[]]$ConfiguredOwners,
        [Parameter(Mandatory)][bool]$HasReadOperations,
        [Parameter(Mandatory)][bool]$HasWriteOperations,
        [Parameter(Mandatory)][bool]$HasIdempotencyReplay,
        [Parameter(Mandatory)][bool]$HasPostRunReconciliation,
        [Parameter(Mandatory)][bool]$HasScopeIsolation
    )

    if ($RequestsPerOperation -lt 1 -or $RequestsPerOperation -gt 20) { throw 'Mixed smoke permits 1 through 20 requests per configured owner operation.' }
    if ($DurationSeconds -lt 1 -or $DurationSeconds -gt 300) { throw 'Mixed smoke duration must be between 1 and 300 seconds.' }
    if ($ConcurrencyLevels.Count -lt 1 -or $ConcurrencyLevels.Count -gt 3 -or @($ConcurrencyLevels | Where-Object { $_ -lt 1 -or $_ -gt 4 }).Count -gt 0) {
        throw 'Mixed smoke permits one to three concurrency levels, each between 1 and 4.'
    }
    if (@($ConcurrencyLevels | Sort-Object -Unique).Count -ne $ConcurrencyLevels.Count) { throw 'Mixed smoke concurrency levels must be unique.' }
    if (-not $HasReadOperations -or -not $HasWriteOperations -or -not $HasIdempotencyReplay -or -not $HasPostRunReconciliation -or -not $HasScopeIsolation) {
        throw 'Mixed smoke requires reads, writes, idempotency replay, post-run reconciliation, and scope isolation.'
    }
    $missing = @($RequiredOwners | Where-Object { $_ -notin $ConfiguredOwners })
    if ($missing.Count -gt 0) { throw "Mixed smoke is missing required owner operations: $($missing -join ', ')." }

    [pscustomobject]@{
        RequestsPerOperation = $RequestsPerOperation
        ConcurrencyLevels = @($ConcurrencyLevels)
        DurationSeconds = $DurationSeconds
        RequiredOwners = @($RequiredOwners)
        ConfiguredOwners = @($ConfiguredOwners)
        ReadWriteMixed = $true
        IdempotencyReplay = $true
        PostRunReconciliation = $true
        ScopeIsolation = $true
    }
}

function Assert-MixedOwnerOperationSet {
    param(
        [Parameter(Mandatory)][AllowEmptyCollection()][object[]]$Operations,
        [Parameter(Mandatory)][string[]]$RequiredOwners
    )

    if ($Operations.Count -eq 0) { throw 'At least one owner operation is required.' }
    $seen = @{}
    foreach ($operation in $Operations) {
        $owner = [string]$operation.owner
        $kind = [string]$operation.kind
        $method = [string]$operation.method
        $path = [string]$operation.path
        $tenantId = [Guid]::Empty
        $entityId = [Guid]::Empty
        if ($owner -notin $RequiredOwners) { throw "Unsupported owner operation '$owner'." }
        if ($kind -notin @('read', 'write') -or $method -notin @('GET', 'POST')) { throw "Operation '$($operation.name)' has an unsupported method or kind." }
        if (-not $path.StartsWith('/api/v1/', [StringComparison]::Ordinal) -or $path.Contains('..') -or $path.Contains('://')) { throw "Operation '$($operation.name)' must use an internal API path." }
        if (-not [Guid]::TryParse([string]$operation.tenantId, [ref]$tenantId) -or -not [Guid]::TryParse([string]$operation.legalEntityId, [ref]$entityId)) {
            throw "Operation '$($operation.name)' requires tenant and legal-entity scope IDs."
        }
        $operationKey = "$tenantId|$entityId|$owner|$($operation.name)"
        if ($seen.ContainsKey($operationKey)) { throw "Duplicate owner operation '$operationKey'." }
        $seen[$operationKey] = $true
        if ($kind -eq 'read' -and $method -ne 'GET') { throw "Read operation '$($operation.name)' must use GET." }
        if ($kind -eq 'write') {
            if ($method -ne 'POST' -or [string]::IsNullOrWhiteSpace([string]$operation.responseIdPath) -or [string]::IsNullOrWhiteSpace([string]$operation.readBackPath) -or [string]::IsNullOrWhiteSpace([string]$operation.readBackIdPath)) {
                throw "Write operation '$($operation.name)' requires POST and response/read-back ID paths."
            }
            if ($operation.idempotencyReplay -and [string]::IsNullOrWhiteSpace([string]$operation.idempotencyKey)) { throw "Idempotency replay operation '$($operation.name)' requires a stable scenario key." }
            if ([string]::IsNullOrWhiteSpace([string]$operation.cleanupPath)) {
                if (-not ($operation.idempotencyReplay -and $operation.stableIdempotencyKey -and [string]$operation.idempotencyKey -notmatch '\{\{runId\}\}')) {
                    throw "Write operation '$($operation.name)' requires an owner cleanup path or a repeat-safe stable idempotency fixture."
                }
                if (($operation.body | ConvertTo-Json -Compress -Depth 12) -match '\{\{runId\}\}') { throw "Stable idempotency fixture '$($operation.name)' cannot include a per-run payload value." }
            }
            elseif ([string]$operation.cleanupMethod -notin @('POST', 'DELETE')) {
                throw "Owner cleanup for '$($operation.name)' must use POST or DELETE."
            }
        }
    }

    foreach ($owner in $RequiredOwners) {
        foreach ($kind in @('read', 'write')) {
            if (@($Operations | Where-Object { $_.owner -eq $owner -and $_.kind -eq $kind }).Count -eq 0) { throw "Required $kind coverage is missing for '$owner'." }
        }
    }
    $tenantCount = @($Operations | ForEach-Object { [string]$_.tenantId } | Sort-Object -Unique).Count
    $entityCount = @($Operations | ForEach-Object { [string]$_.legalEntityId } | Sort-Object -Unique).Count
    if ($tenantCount -lt 2 -or $entityCount -lt 2) { throw 'The operation set must cover at least two tenant and two legal-entity scopes.' }
    if (@($Operations | Where-Object { $_.kind -eq 'write' -and $_.idempotencyReplay }).Count -eq 0) { throw 'At least one owner write must declare an idempotency replay contract.' }
    return @($Operations)
}

function New-MixedOwnerExecutionPlan {
    param(
        [Parameter(Mandatory)][object[]]$Operations,
        [Parameter(Mandatory)][int[]]$ConcurrencyLevels,
        [Parameter(Mandatory)][ValidateRange(1, 20)][int]$ReadRequestsPerOperation
    )

    $plan = [Collections.Generic.List[object]]::new()
    foreach ($level in $ConcurrencyLevels) {
        foreach ($operation in $Operations) {
            if ($operation.kind -eq 'read') {
                for ($index = 1; $index -le $ReadRequestsPerOperation; $index++) {
                    $plan.Add([pscustomobject]@{ Phase = 'concurrent-read'; Owner = $operation.owner; Operation = $operation.name; TenantId = $operation.tenantId; LegalEntityId = $operation.legalEntityId; Concurrency = $level; RequestIndex = $index })
                }
            }
        }
    }
    $replayConcurrency = ($ConcurrencyLevels | Measure-Object -Maximum).Maximum
    foreach ($operation in @($Operations | Where-Object kind -eq 'write')) {
        $plan.Add([pscustomobject]@{ Phase = 'single-write'; Owner = $operation.owner; Operation = $operation.name; TenantId = $operation.tenantId; LegalEntityId = $operation.legalEntityId; Concurrency = 1; RequestIndex = 1 })
        if ($operation.idempotencyReplay) {
            for ($index = 1; $index -le $replayConcurrency; $index++) {
                $plan.Add([pscustomobject]@{ Phase = 'same-key-replay'; Owner = $operation.owner; Operation = $operation.name; TenantId = $operation.tenantId; LegalEntityId = $operation.legalEntityId; Concurrency = $replayConcurrency; RequestIndex = $index })
            }
        }
        $plan.Add([pscustomobject]@{ Phase = 'owner-readback'; Owner = $operation.owner; Operation = $operation.name; TenantId = $operation.tenantId; LegalEntityId = $operation.legalEntityId; Concurrency = 1; RequestIndex = 1 })
        if (-not [string]::IsNullOrWhiteSpace([string]$operation.cleanupPath)) {
            $plan.Add([pscustomobject]@{ Phase = 'owner-cleanup'; Owner = $operation.owner; Operation = $operation.name; TenantId = $operation.tenantId; LegalEntityId = $operation.legalEntityId; Concurrency = 1; RequestIndex = 1 })
        }
    }
    return @($plan)
}

function Summarize-MixedWorkloadResults {
    param([Parameter(Mandatory)][object[]]$Results)

    $operations = @($Results | Group-Object { "$($_.TenantId)|$($_.LegalEntityId)|$($_.Owner)|$($_.Operation)" } | ForEach-Object {
        $items = @($_.Group)
        [pscustomobject]@{
            ScopeKey = $_.Name
            Requests = $items.Count
            Successes = @($items | Where-Object Success).Count
            Errors = @($items | Where-Object { -not $_.Success }).Count
            IdempotencyReplays = @($items | Where-Object IdempotencyReplay).Count
            Reconciled = (@($items | Where-Object { -not $_.Reconciled }).Count -eq 0)
            Latency = Get-LatencySummary -Values @($items | ForEach-Object { [double]$_.Milliseconds })
        }
    })
    [pscustomobject]@{
        OperationCount = $operations.Count
        RequestCount = $Results.Count
        ErrorCount = @($Results | Where-Object { -not $_.Success }).Count
        UnreconciledCount = @($Results | Where-Object { -not $_.Reconciled }).Count
        Operations = $operations
        Passed = $Results.Count -gt 0 -and @($Results | Where-Object { -not $_.Success -or -not $_.Reconciled }).Count -eq 0
    }
}

function Assert-MixedIsolationProbe {
    param(
        [Parameter(Mandatory)][object]$Probe,
        [Parameter(Mandatory)][object[]]$Identities
    )

    $scope = [string]$Probe.scope
    $identityMatches = @($Identities | Where-Object { [string]$_.name -eq [string]$Probe.identity })
    if ($identityMatches.Count -ne 1) { throw 'Isolation probe must name exactly one authenticated identity.' }
    $identity = $identityMatches[0]
    $targetTenant = [string]$Probe.targetTenantId
    $targetEntity = [string]$Probe.targetLegalEntityId
    $expected = @($Probe.expectedStatusCodes | ForEach-Object { [int]$_ })
    if ($expected.Count -eq 0 -or @($expected | Where-Object { $_ -notin @(401, 403, 404) }).Count -gt 0) {
        throw 'Isolation probes must expect an authorization denial status (401, 403, or 404).'
    }
    if (-not [string]$Probe.path -or -not ([string]$Probe.path).StartsWith('/api/v1/', [StringComparison]::Ordinal) -or ([string]$Probe.path).Contains('..')) {
        throw 'Isolation probe must use an internal API path.'
    }

    if ($scope -eq 'tenant') {
        if ($targetTenant -eq [string]$identity.tenantId) { throw 'Tenant isolation probe must target a different tenant.' }
        $targetKnown = @($Identities | Where-Object { [string]$_.tenantId -eq $targetTenant -and $targetEntity -in @($_.legalEntityIds | ForEach-Object { [string]$_ }) }).Count -gt 0
        if (-not $targetKnown) { throw 'Tenant probe target legal entity must belong to a second scenario tenant identity.' }
    }
    elseif ($scope -eq 'legalEntity') {
        if ($targetTenant -ne [string]$identity.tenantId) { throw 'Legal-entity isolation probe must stay within the authenticated tenant.' }
        if ($targetEntity -in @($identity.legalEntityIds | ForEach-Object { [string]$_ })) { throw 'Legal-entity isolation probe must target an entity outside the authenticated identity scope.' }
        $targetKnown = @($Identities | Where-Object { $_ -ne $identity -and [string]$_.tenantId -eq $targetTenant -and $targetEntity -in @($_.legalEntityIds | ForEach-Object { [string]$_ }) }).Count -gt 0
        if (-not $targetKnown) { throw 'Legal-entity probe target must be an existing fixture entity in the same tenant.' }
    }
    else { throw 'Isolation probe scope must be tenant or legalEntity.' }

    return $true
}

function Assert-MixedWorkloadResourceHeadroom {
    param([Parameter(Mandatory)][double]$CommitHeadroomGiB, [ValidateRange(1, 16)][int]$MinimumGiB = 4)
    if ([double]::IsNaN($CommitHeadroomGiB) -or [double]::IsInfinity($CommitHeadroomGiB) -or $CommitHeadroomGiB -lt $MinimumGiB) {
        throw "Mixed workload requires at least $MinimumGiB GiB Windows commit headroom."
    }
    return [pscustomobject]@{ CommitHeadroomGiB = [Math]::Round($CommitHeadroomGiB, 2); MinimumCommitHeadroomGiB = $MinimumGiB; Passed = $true }
}

function Assert-MixedIsolationProbeSet {
    param([Parameter(Mandatory)][object[]]$Probes, [Parameter(Mandatory)][object[]]$Identities)
    if ($Identities.Count -lt 3) { throw 'Tenant and legal-entity isolation require at least three scoped identities across two tenants.' }
    if ($Probes.Count -lt 2) { throw 'Mixed workload requires both tenant and legal-entity isolation probes.' }
    foreach ($probe in $Probes) { [void](Assert-MixedIsolationProbe -Probe $probe -Identities $Identities) }
    $scopes = @($Probes | ForEach-Object { [string]$_.scope } | Sort-Object -Unique)
    $requiredScopes = @('tenant', 'legalEntity')
    if (@($requiredScopes | Where-Object { $_ -notin $scopes }).Count -gt 0) { throw 'Mixed workload requires both tenant and legal-entity isolation probes.' }
    return $true
}
