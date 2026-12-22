$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot '..\..\DbMigrator\Database\file-recovery-verification.helpers.ps1')
. (Join-Path $PSScriptRoot 'platform-performance-helpers.ps1')

function Assert-True { param([bool]$Value, [string]$Message); if (-not $Value) { throw $Message } }
function Assert-Throws { param([scriptblock]$Action, [string]$Message); $threw = $false; try { & $Action } catch { $threw = $true }; if (-not $threw) { throw $Message } }

$tenantA = [Guid]'6b89da6c-c122-4f46-9b35-b2ea02879e00'
$tenantB = [Guid]'7c90eb7d-d233-4057-8c46-c3fb13980f11'
$fileId = [Guid]'8da1fc8e-e344-4168-9d57-d4ac240a1022'
$key = "tenant/$tenantA/expenses/receipt/$fileId/$fileId"
$digest = 'a' * 64
$reference = [pscustomobject]@{ fileRef = $fileId.ToString('D'); tenantId = $tenantA.ToString('D'); ownerModule = 'expenses'; ownerEntityType = 'receipt'; ownerEntityId = [Guid]::NewGuid().ToString('D'); objectKey = $key; sizeBytes = '128'; sha256 = $digest; status = 'Ready' }
$object = [pscustomobject]@{ key = $key; sizeBytes = 128; sha256 = $digest }
$match = Compare-FileRecoveryInventory -TenantId $tenantA -References @($reference) -Objects @($object)
Assert-True $match.Passed 'Matching tenant-scoped file reference and object must pass.'

$missing = Compare-FileRecoveryInventory -TenantId $tenantA -References @($reference) -Objects @()
Assert-True (-not $missing.Passed -and $missing.MissingObjectKeys.Count -eq 1) 'Missing object must fail visibly.'
$mismatch = Compare-FileRecoveryInventory -TenantId $tenantA -References @($reference) -Objects @([pscustomobject]@{ key = $key; sizeBytes = 129; sha256 = ('b' * 64) })
Assert-True (-not $mismatch.Passed -and $mismatch.ChecksumMismatchKeys.Count -eq 1 -and $mismatch.SizeMismatchKeys.Count -eq 1) 'Checksum and size mismatch must fail visibly.'
$extraObject = [pscustomobject]@{ key = "tenant/$tenantA/expenses/receipt/$fileId/orphan"; sizeBytes = 1; sha256 = $digest }
$extra = Compare-FileRecoveryInventory -TenantId $tenantA -References @($reference) -Objects @($object, $extraObject)
Assert-True (-not $extra.Passed -and $extra.ExtraObjectKeys.Count -eq 1) 'Unreferenced private objects must be reported as extras.'
$duplicate = Compare-FileRecoveryInventory -TenantId $tenantA -References @($reference, $reference) -Objects @($object)
Assert-True (-not $duplicate.Passed -and $duplicate.InvalidReferenceReasons -contains 'duplicate_object_reference') 'Duplicate database object references must fail.'
$foreignKey = $reference | ConvertTo-Json | ConvertFrom-Json
$foreignKey.objectKey = "tenant/$tenantB/expenses/receipt/$fileId/$fileId"
$foreign = Compare-FileRecoveryInventory -TenantId $tenantA -References @($foreignKey) -Objects @($object)
Assert-True (-not $foreign.Passed -and $foreign.InvalidReferenceReasons.Count -gt 0) 'Cross-tenant object references must be rejected.'
$sourceManifest = [pscustomobject]@{ schemaVersion = 1; tenantId = $tenantA.ToString('D'); database = 'source_db'; bucket = 'source-private'; references = @($reference) }
$targetManifest = [pscustomobject]@{ schemaVersion = 1; tenantId = $tenantA.ToString('D'); database = 'recovery_verify_0123456789abcdef'; bucket = 'target-private'; isolatedRecoveryTarget = $true; references = @($reference); objects = @($object) }
$manifestMatch = Compare-FileRecoveryManifests -Expected $sourceManifest -Actual $targetManifest
Assert-True $manifestMatch.Passed 'Matching source and isolated recovery manifests must pass.'
$targetManifest.bucket = 'source-private'
Assert-Throws { Compare-FileRecoveryManifests -Expected $sourceManifest -Actual $targetManifest } 'Recovery must not compare in the same bucket.'
$targetManifest.bucket = 'target-private'
$targetManifest.tenantId = $tenantB.ToString('D')
Assert-Throws { Compare-FileRecoveryManifests -Expected $sourceManifest -Actual $targetManifest } 'Cross-tenant recovery comparison must be rejected.'
$targetManifest.tenantId = $tenantA.ToString('D')
$pendingReference = $reference | ConvertTo-Json | ConvertFrom-Json
$pendingReference.status = 'Uploading'
$pending = Compare-FileRecoveryInventory -TenantId $tenantA -References @($pendingReference) -Objects @($object)
Assert-True (-not $pending.Passed -and $pending.UnresolvedFileCount -eq 1) 'In-flight upload states must block a recovery comparison.'
Assert-Throws { Assert-RecoveryDatabaseTarget -DatabaseName 'todir' -SourceDatabaseName 'todir' -IsolatedRecoveryTarget } 'Shared Development database must not be accepted as a recovery target.'
Assert-Throws { Assert-RecoveryDatabaseTarget -DatabaseName 'recovery_verify_target_1' -SourceDatabaseName 'todir' -IsolatedRecoveryTarget } 'Target naming guard must reject arbitrary recovery database names.'
Assert-RecoveryDatabaseTarget -DatabaseName 'recovery_verify_0123456789abcdef' -SourceDatabaseName 'todir' -IsolatedRecoveryTarget | Out-Null

$profile = Assert-MixedWorkloadProfile -RequestsPerOperation 3 -ConcurrencyLevels @(1, 2, 4) -DurationSeconds 120 -RequiredOwners @('Sales', 'Purchasing', 'Inventory', 'Invoicing', 'Payments') -ConfiguredOwners @('Sales', 'Purchasing', 'Inventory', 'Invoicing', 'Payments') -HasReadOperations $true -HasWriteOperations $true -HasIdempotencyReplay $true -HasPostRunReconciliation $true -HasScopeIsolation $true
Assert-True ($profile.ReadWriteMixed -and $profile.IdempotencyReplay -and $profile.PostRunReconciliation) 'Valid mixed workload contract must be retained.'
Assert-Throws { Assert-MixedWorkloadProfile -RequestsPerOperation 21 -ConcurrencyLevels @(1) -DurationSeconds 120 -RequiredOwners @('Sales') -ConfiguredOwners @('Sales') -HasReadOperations $true -HasWriteOperations $true -HasIdempotencyReplay $true -HasPostRunReconciliation $true -HasScopeIsolation $true } 'Request bound must reject excessive workload.'
Assert-Throws { Assert-MixedWorkloadProfile -RequestsPerOperation 1 -ConcurrencyLevels @(1, 2, 3, 4) -DurationSeconds 120 -RequiredOwners @('Sales') -ConfiguredOwners @('Sales') -HasReadOperations $true -HasWriteOperations $true -HasIdempotencyReplay $true -HasPostRunReconciliation $true -HasScopeIsolation $true } 'Concurrency-level count must be bounded.'
Assert-Throws { Assert-MixedWorkloadProfile -RequestsPerOperation 1 -ConcurrencyLevels @(1, 1) -DurationSeconds 120 -RequiredOwners @('Sales') -ConfiguredOwners @('Sales') -HasReadOperations $true -HasWriteOperations $true -HasIdempotencyReplay $true -HasPostRunReconciliation $true -HasScopeIsolation $true } 'Duplicate concurrency levels must be rejected.'
Assert-Throws { Assert-MixedWorkloadProfile -RequestsPerOperation 1 -ConcurrencyLevels @(1) -DurationSeconds 301 -RequiredOwners @('Sales') -ConfiguredOwners @('Sales') -HasReadOperations $true -HasWriteOperations $true -HasIdempotencyReplay $true -HasPostRunReconciliation $true -HasScopeIsolation $true } 'Duration bound must reject an unbounded run.'
Assert-Throws { Assert-MixedWorkloadProfile -RequestsPerOperation 1 -ConcurrencyLevels @(1) -DurationSeconds 120 -RequiredOwners @('Sales', 'Purchasing') -ConfiguredOwners @('Sales') -HasReadOperations $true -HasWriteOperations $true -HasIdempotencyReplay $true -HasPostRunReconciliation $true -HasScopeIsolation $true } 'Missing owner coverage must fail.'
Assert-MixedWorkloadResourceHeadroom -CommitHeadroomGiB 4.0 | Out-Null
Assert-Throws { Assert-MixedWorkloadResourceHeadroom -CommitHeadroomGiB 3.99 } 'Mixed workload resource guard must reject less than 4 GiB commit headroom.'

$entityA1 = [Guid]::NewGuid().ToString('D')
$entityA2 = [Guid]::NewGuid().ToString('D')
$entityB1 = [Guid]::NewGuid().ToString('D')
$identities = @(
    [pscustomobject]@{ name = 'tenant-a-entity-one'; tenantId = $tenantA.ToString('D'); legalEntityIds = @($entityA1) },
    [pscustomobject]@{ name = 'tenant-a-entity-two'; tenantId = $tenantA.ToString('D'); legalEntityIds = @($entityA2) },
    [pscustomobject]@{ name = 'tenant-b'; tenantId = $tenantB.ToString('D'); legalEntityIds = @($entityB1) }
)
$tenantProbe = [pscustomobject]@{ scope = 'tenant'; identity = 'tenant-a-entity-one'; targetTenantId = $tenantB.ToString('D'); targetLegalEntityId = $entityB1; path = '/api/v1/inventory/legal-entities/{{legalEntityId}}/balances'; expectedStatusCodes = @(403, 404) }
$entityProbe = [pscustomobject]@{ scope = 'legalEntity'; identity = 'tenant-a-entity-one'; targetTenantId = $tenantA.ToString('D'); targetLegalEntityId = $entityA2; path = '/api/v1/inventory/legal-entities/{{legalEntityId}}/balances'; expectedStatusCodes = @(403, 404) }
Assert-MixedIsolationProbe -Probe $tenantProbe -Identities $identities | Out-Null
Assert-MixedIsolationProbe -Probe $entityProbe -Identities $identities | Out-Null
Assert-MixedIsolationProbeSet -Probes @($tenantProbe, $entityProbe) -Identities $identities | Out-Null
Assert-Throws { Assert-MixedIsolationProbeSet -Probes @($tenantProbe) -Identities $identities } 'Mixed workload must contain tenant and legal-entity probes.'
Assert-Throws { Assert-MixedIsolationProbeSet -Probes @($tenantProbe, $entityProbe) -Identities @($identities[0], $identities[2]) } 'Entity isolation requires a separately scoped identity in the same tenant.'
$tenantProbe.expectedStatusCodes = @(200)
Assert-Throws { Assert-MixedIsolationProbe -Probe $tenantProbe -Identities $identities } 'An isolation probe must not classify an allowed status as denial.'
$entityProbe.targetTenantId = $tenantB.ToString('D')
Assert-Throws { Assert-MixedIsolationProbe -Probe $entityProbe -Identities $identities } 'A legal-entity probe must not silently become cross-tenant isolation.'

$operationOwners = @('Sales', 'Purchasing', 'Inventory', 'Invoicing', 'Payments')
$operations = [Collections.Generic.List[object]]::new()
for ($index = 0; $index -lt $operationOwners.Count; $index++) {
    $tenant = if ($index % 2 -eq 0) { $tenantA } else { $tenantB }
    $entity = [Guid]::NewGuid()
    $owner = $operationOwners[$index]
    $operations.Add([pscustomobject]@{ owner = $owner; name = "$($owner.ToLowerInvariant())-read"; kind = 'read'; method = 'GET'; path = "/api/v1/$($owner.ToLowerInvariant())/legal-entities/{{legalEntityId}}/list"; tenantId = $tenant.ToString('D'); legalEntityId = $entity.ToString('D') })
    $stableInventory = $owner -eq 'Inventory'
    $operations.Add([pscustomobject]@{ owner = $owner; name = "$($owner.ToLowerInvariant())-write"; kind = 'write'; method = 'POST'; path = "/api/v1/$($owner.ToLowerInvariant())/legal-entities/{{legalEntityId}}/drafts"; tenantId = $tenant.ToString('D'); legalEntityId = $entity.ToString('D'); responseIdPath = 'id'; readBackPath = "/api/v1/$($owner.ToLowerInvariant())/legal-entities/{{legalEntityId}}/drafts/{{recordId}}"; readBackIdPath = 'id'; cleanupPath = if ($stableInventory) { '' } else { "/api/v1/$($owner.ToLowerInvariant())/legal-entities/{{legalEntityId}}/drafts/{{recordId}}/cancel" }; cleanupMethod = if ($stableInventory) { '' } else { 'POST' }; idempotencyReplay = $stableInventory; stableIdempotencyKey = $stableInventory; idempotencyKey = if ($stableInventory) { 'rel3-acceptance-inventory-opening-v1' } else { '' }; body = @{ legalEntityId = $entity.ToString('D'); idempotencyKey = if ($stableInventory) { 'rel3-acceptance-inventory-opening-v1' } else { $null } } })
}
$validatedOperations = @(Assert-MixedOwnerOperationSet -Operations @($operations) -RequiredOwners $operationOwners)
Assert-True ($validatedOperations.Count -eq 10) 'Scenario validator must preserve all required owner read/write operations.'
$executionPlan = @(New-MixedOwnerExecutionPlan -Operations $validatedOperations -ConcurrencyLevels @(1, 2) -ReadRequestsPerOperation 2)
Assert-True (@($executionPlan | Where-Object Phase -eq 'concurrent-read').Count -eq 20) 'Execution plan must include configured concurrent read samples.'
Assert-True (@($executionPlan | Where-Object Phase -eq 'same-key-replay').Count -eq 2) 'Execution plan must include bounded concurrent idempotency replay.'
Assert-True (@($executionPlan | Where-Object Phase -eq 'owner-readback').Count -eq 5 -and @($executionPlan | Where-Object Phase -eq 'owner-cleanup').Count -eq 4) 'Each owner write must run once with owner readback and either cleanup or a stable idempotency fixture.'
$operations[1].readBackPath = ''
Assert-Throws { Assert-MixedOwnerOperationSet -Operations @($operations) -RequiredOwners $operationOwners } 'Missing owner readback must fail closed.'
$operations[1].readBackPath = '/api/v1/sales/legal-entities/{{legalEntityId}}/drafts/{{recordId}}'
$operations[9].path = 'https://example.invalid/api/v1/payments'
Assert-Throws { Assert-MixedOwnerOperationSet -Operations @($operations) -RequiredOwners $operationOwners } 'Absolute operation URLs must be rejected.'

$results = @(
    [pscustomobject]@{ TenantId = $tenantA; LegalEntityId = [Guid]::NewGuid(); Owner = 'Sales'; Operation = 'read'; Success = $true; Reconciled = $true; IdempotencyReplay = $false; Milliseconds = 10 },
    [pscustomobject]@{ TenantId = $tenantA; LegalEntityId = [Guid]::NewGuid(); Owner = 'Payments'; Operation = 'replay'; Success = $true; Reconciled = $true; IdempotencyReplay = $true; Milliseconds = 25 },
    [pscustomobject]@{ TenantId = $tenantB; LegalEntityId = [Guid]::NewGuid(); Owner = 'Purchasing'; Operation = 'read'; Success = $false; Reconciled = $false; IdempotencyReplay = $false; Milliseconds = 50 }
)
$summary = Summarize-MixedWorkloadResults -Results $results
Assert-True ($summary.RequestCount -eq 3 -and $summary.ErrorCount -eq 1 -and $summary.UnreconciledCount -eq 1 -and -not $summary.Passed) 'Mixed result calculation must preserve failures and reconciliation defects.'
$passingSummary = Summarize-MixedWorkloadResults -Results @($results[0], $results[1])
Assert-True ($passingSummary.Passed -and $passingSummary.Operations.Count -eq 2) 'Passing mixed result summary must preserve operation and scope groups.'

Write-Output 'file-recovery-verification.tests.ps1: PASS'
