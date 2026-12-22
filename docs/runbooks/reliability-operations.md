# Reliability operations and recovery coordination

This runbook joins existing owner procedures for API/Worker operation, PostgreSQL recovery, private object storage, and the durable Outbox/Inbox. It is an operational sequence, not an SLA or an authorization to operate on Production. Start with [platform operations](platform-operations.md), [database restore](database-restore.md), [object storage outage](object-storage-outage.md), [RabbitMQ outage](rabbitmq-outage.md), [Worker outage](worker-outage.md), [Outbox backlog](outbox-backlog.md), [observability](observability.md), and [deploy](deploy.md) for component-specific commands.

## Controlled service start and stop

Use the approved environment orchestrator and exact release manifest; do not invent a second startup path or use Development credentials in staging. Before start, verify target identity, secret references, storage capacity, backup freshness and alert receiver. Start PostgreSQL and RabbitMQ first and wait for their health checks; start MinIO and its policy/bootstrap, then ClamAV and wait for scanner readiness; run the dedicated DbMigrator only for the approved release; start API and Worker; expose Web/ingress last. Verify API readiness, Worker readiness and recent cycle, authenticated scoped read, object/scanner health, Outbox age and monitoring targets before admitting writes.

For planned shutdown, announce/fence new ingress or writes using the environment's approved traffic controls; do not terminate business writes mid-transaction. Stop Web/ingress admission, allow bounded in-flight API requests to complete, stop API writers, then stop Workers only after recording pending Outbox/Inbox work and external-effect states. Keep PostgreSQL, broker and object storage available until processes exit cleanly and evidence is captured. Stop infrastructure only through the approved environment plan. Never use volume-removing compose flags or prune commands as a shutdown procedure. For unexpected dependency failures, follow the specific outage runbook and retain durable work for recovery.

## Operating profile and evidence labels

Maintain one profile per approved release candidate. Record the following fields without substituting estimates for measurements:

| Field | Proposed profile | Owner-approved target | Measured result / evidence |
|---|---|---|---|
| Pilot legal entities and active users | TBD | TBD | Record exact isolated scope |
| Concurrent authenticated sessions and operation concurrency | TBD | TBD | Record harness and achieved concurrency |
| Read/write mix by owner (Sales, Purchasing, Inventory, Invoicing, Payments) | TBD | TBD | Record operation counts and outcome states |
| Starting records, attachments, daily growth, retention | TBD | TBD | Record source and observed storage delta |
| API latency p50/p95/p99, throughput, errors and query counts | TBD | TBD | Record raw bounded samples and summaries |
| API/Worker/database/broker/object/scanner resource use | TBD | TBD | Record time window, units and source |
| Backup interval, restore point, RPO/RTO and recovery approval | TBD | TBD | Do not fill with local P7 duration |
| Alert thresholds, recipients and escalation coverage | TBD | TBD | Record approved rule revision and delivery proof |

`TBD` means no approved or measured value exists. Product Owner approval must identify the exact workload, data assumptions and intended commercial scope. Engineering may suggest a profile, but cannot convert it to an approved target. Local load scripts' `diagnostic`, `load`, or `stress` labels are harness modes, not service commitments. REL-3 authorizes only a bounded local functional smoke, not high-volume stress.

## Coordinated database and private attachment recovery

Use the recovery sequence below only on an approved isolated recovery target. Do not restore over canonical Development or a live database. The source stays fenced and untouched until integrity, access and external-effect reconciliation complete.

1. Declare incident owner, approval, source release/manifest, recovery point, tenant/legal-entity scope, and intended write-fence. Suspend API writes and external-effecting consumers through their approved operational controls. Preserve current database, object-store and broker evidence.
2. Resolve and verify the database backup manifest, encryption key reference, SHA-256, PostgreSQL major version and backup boundary. Resolve the corresponding private-object version/backup boundary and its provider-side integrity evidence. Database metadata is not attachment content.
3. Allocate a separately owned isolated database and private object-store target. Verify bucket privacy, service identity and least-privilege rights. Do not reuse a production bucket, shared Development volume, or a target whose ownership is ambiguous.
4. Restore database and object bytes to the selected coordinated recovery boundary. Verify backup and object checksums, object-owner metadata, tenant/legal-entity reference scope, and that every required database reference resolves to the expected private object. Report missing, extra, foreign-scope, quarantined and intentionally expired objects separately; do not repair records by direct table mutation.
5. Run the canonical DbMigrator only where the source version requires it. Verify migration identity/checksums, roles/grants, FORCE RLS, authenticated runtime-role owner reads, API readiness and object download through the supported Platform Files contract. Confirm application, database and object boundaries are isolated.
6. Keep Workers and external-effecting consumers fenced. Inspect durable Outbox/Inbox leases, provider idempotency keys and uncertain outcomes. Reconcile against provider state before resuming; replay only through the existing owner path and only after an authorized decision. Prove no duplicate journal, stock movement, notification, invoice submission or payment effect.
7. Run owner-level integrity checks for financial balances, inventory movements, audit trail, attachment references and representative read/write operations. Record requested and actual recovery points, data loss interval, elapsed times per stage, commit/release identity, object/version IDs, checksums, operator and evidence locations. Compare to approved RPO/RTO only if approved targets exist.
8. Obtain recovery approval, switch traffic only through the deployment runbook, and monitor readiness, Outbox/Inbox, broker, object-store, scanner and business-state reconciliation. Preserve the source until the recovery owner authorizes disposition.

Any checksum mismatch, wrong legal-entity reference, unexpected missing/extra object, foreign object, untrusted key, failed RLS/readiness, migration drift, or unresolved external outcome is a hard stop. No direct SQL balancing, attachment re-keying, blind message replay or cleanup of unowned resources is permitted. Actual combined recovery remains unaccepted until this sequence is executed on an approved isolated environment.

### Executable Platform Files verification

Existing database backup entrypoints remain `backend/DbMigrator/Database/backup.ps1`, `restore-verify.ps1`, and `pitr-recovery-drill.ps1`. They do not back up private object bytes. Platform Files previously had owner reference checks and S3 upload/read/delete, but no object inventory or recovery comparison command. `backend/DbMigrator/Database/verify-file-recovery.ps1` now supplies a read-only tenant-scoped verification boundary: it reads Platform `file_record` metadata through PostgreSQL `erp_app` with RLS context, lists the matching S3 tenant prefix, streams each object through SHA-256 without writing plaintext to disk, and compares keys, sizes, hashes, tenant ownership and upload lifecycle state. `file-recovery-verification.helpers.ps1` contains the pure validation and source/isolated-target reconciliation used by the script.

Prepare a source manifest only after writes are fenced and after the approved provider has established an immutable object backup/version boundary. Required PostgreSQL environment: `PGHOST`, `PGPORT`, `PGDATABASE`, `PGUSER=erp_app`, `PGPASSFILE`, and `PGSSLMODE=verify-full` for remote hosts. Required S3 environment: an approved credential provider, `AWS_REGION`, and optional HTTPS `AWS_ENDPOINT_URL_S3`. Credentials must not be placed on command lines or in manifests. Example source capture:

```powershell
$tenantId = [Guid]$env:TODIR_REL3_TENANT_ID
$sourceBucket = $env:TODIR_REL3_SOURCE_BUCKET
$sourceDatabase = $env:PGDATABASE
$runId = [Guid]::NewGuid().ToString('N')
pwsh -NoProfile -File backend/DbMigrator/Database/verify-file-recovery.ps1 `
  -Mode Capture -TenantId $tenantId -Bucket $sourceBucket `
  -SourceDatabase $sourceDatabase -MaximumObjects 1000 `
  -OutputPath "artifacts/recovery/$runId-source-files.json"
```

After the approved provider restores object bytes into a different private target bucket and the database has been restored to a unique `recovery_verify_<8-40-hex>` database, set `PGDATABASE` to that target and compare:

```powershell
$env:PGDATABASE = $env:TODIR_REL3_TARGET_DATABASE
if ([string]::IsNullOrWhiteSpace($env:PGDATABASE)) { throw 'Set TODIR_REL3_TARGET_DATABASE to the isolated recovery_verify_<hex> database.' }
$targetBucket = $env:TODIR_REL3_TARGET_BUCKET
pwsh -NoProfile -File backend/DbMigrator/Database/verify-file-recovery.ps1 `
  -Mode Compare -TenantId $tenantId -Bucket $targetBucket `
  -SourceDatabase $sourceDatabase -ExpectedManifestPath "artifacts/recovery/$runId-source-files.json" `
  -IsolatedRecoveryTarget -MaximumObjects 1000 `
  -OutputPath "artifacts/recovery/$runId-target-files.json"
```

The command refuses a shared Development database as its recovery target, a shared source/target database or bucket, cross-tenant object keys, missing/extra objects, size/hash drift, duplicate references and non-terminal file records. It never copies, deletes or restores objects. It validates Platform file-record-to-object references only; each business owner must separately verify its record-to-file ownership through the existing owner capability. Provider-native backup, version IDs, point-in-time coordination and restore remain deployment/provider acceptance. Raise `-MaximumObjects` only after measuring a justified tenant scope and available resources.

### Authenticated mixed-owner workload preparation

The existing platform performance benchmark is a local Development-database benchmark with a disposable database clone. It is useful inherited evidence but is not a staging workload: it lacks a complete Sales/Purchasing/Inventory/Invoicing/Payments scenario with scoped read/write, idempotent replay, owner read-back, cleanup and cross-scope denial. `backend/Tests/Performance/mixed-owner-workload.ps1` now runs that configurable contract against one exact HTTPS staging origin. The protected scenario JSON must identify at least three existing test-owned scoped identities across two tenants, including two separately authorized legal entities in one tenant, one bounded read and one owner-created/write-readback-cleanup operation for each required owner, and both tenant and legal-entity denial probes. Its idempotency replay can use the existing Inventory opening-batch contract: `POST /api/v1/inventory/legal-entities/{entityId}/opening-stock/batches` with a stable `CreateOpeningStockBatchRequest.IdempotencyKey`, followed by concurrent same-key/same-body requests and the existing `GET .../batches/by-idempotency-key?key=...` owner readback. Use a deterministic test-owned scope and stable body/key so reruns recover the same batch instead of creating an exhaustible sequence. Other writes require explicit owner cleanup routes. The manifest stores password environment-variable names only; passwords remain in the protected process environment. Each replay must return the original persisted ID.

The manifest operation records use: `owner` (`Sales`, `Purchasing`, `Inventory`, `Invoicing`, `Payments`), `name`, `kind` (`read`/`write`), `method`, `path`, `tenantId`, `legalEntityId`, `identity`, and for writes `body`, `responseIdPath`, `readBackPath`, `readBackIdPath`, plus either a documented `idempotencyReplay`/`stableIdempotencyKey`/`idempotencyKey` contract or an owner `cleanupMethod`/`cleanupPath`. `{{legalEntityId}}`, `{{recordId}}`, and `{{runId}}` are the only supported placeholders. The manifest needs at least three scoped identities: two tenants, plus two separately authorized legal entities within one tenant. Each isolation probe declares `scope` (`tenant` or `legalEntity`), authenticated `identity`, target tenant/entity, internal API `path`, and denial-only expected HTTP statuses (`401`, `403`, or `404`). Tenant probes target a second fixture tenant; legal-entity probes target a second entity in the same tenant that is outside the authenticated identity. Both isolation probe types are required. The runner validates both tenant and entity membership after login, bounds read concurrency, runs a write once, replays only the explicitly declared idempotent write concurrently, verifies owner read-back, applies owner cleanup, and records denial results without persisting response bodies.

After the environment owner has supplied an isolated staging API and the scenario fixture manifest, set `TODIR_REL3_API_ORIGIN` and the password variables named by that manifest through the approved secret channel. The exact bounded command is:

```powershell
$runId = [Guid]::NewGuid().ToString('N')
pwsh -NoProfile -File backend/Tests/Performance/mixed-owner-workload.ps1 `
  -ApiBaseUrl $env:TODIR_REL3_API_ORIGIN `
  -ScenarioManifestPath artifacts/performance/rel3-mixed-owner-scenario.json `
  -Concurrency '1,2,4' -RequestsPerReadOperation 2 -DurationSeconds 120 `
  -OutputPath "artifacts/performance/rel3-mixed-owner-$runId.json"
```

This runner enforces at least 4 GiB Windows commit headroom, an HTTPS origin matching the Staging manifest, tenant/legal-entity session scope, bounded concurrency and request counts, same-key concurrent replay, owner read-back, owner cleanup and tenant/legal-entity denial. Its JSON contains sanitized status, latency, error and reconciliation outcomes. It is not a load/stress benchmark and does not set approved capacity targets. No staging scenario fixture or runtime execution is claimed by the local harness preparation.

## Incident triage and recovery order

1. Record UTC start, reporter, affected release SHA, symptom, tenant-safe correlation ID and current dependency health. Do not place invoice IDs, credentials, tokens, signed URLs, payloads or customer data in alert labels or public incident channels.
2. Check process liveness and readiness independently. API readiness requires PostgreSQL; Redis degradation may use the supported PostgreSQL fallback. Worker readiness requires recent successful cycles and its PostgreSQL/RabbitMQ dependencies.
3. Follow the owning dependency runbook. Keep committed durable work intact. Do not manually publish broker events or delete Outbox/Inbox state to make a queue look healthy.
4. Before retrying any operation with an external side effect, read the durable owner state and reconcile uncertain provider outcomes. Retry only with the existing idempotency identity and approved owner API.
5. Capacity incidents: capture host/container memory and CPU, disk, connection-pool saturation, database wait/query evidence, broker queue age, Worker cycle/consumer metrics, Outbox age, object/scanner health and change window. Escalate before adding concurrency or removing data.
6. Recovery is complete only after readiness, pending-work drain, zero unaccounted external outcomes, owner-level business reconciliation and a recorded operator handoff. Use the existing escalation contact schedule approved for the environment; there is no approved production on-call or response-time commitment in this local runbook.

## Release and handover checklist

- Verify clean release SHA and the signed/verified release manifest, immutable image digests, migration inventory, configuration references and secret rotation plan using [deploy](deploy.md).
- Verify API, Web, Worker, database, broker, Redis fallback, MinIO and scanner readiness with the component owners. Never infer a dependency's health from process liveness.
- Confirm backup verification and latest restore-drill evidence, encryption-key custody, private object backup/version retention, target isolation and access review.
- Confirm alert rules, alert receiver, log/trace access, retention, escalation owner and safe diagnostic access are approved for the destination.
- Confirm capacity and workload evidence is for this release, schema, topology, tenant shape and resource allocation. A prior local measurement is not a deployment benchmark.
- Hand over known pending queues, reconciliation obligations, provider-unknown outcomes, unresolved incidents, historical financial dispositions and external approvals. The accepting operator records name, UTC time and explicit acceptance.
- For rollback, use the application compatibility rules in [rollback](rollback.md). Never roll back a database by deleting or rewriting posted facts.

## Customer cutover preparation

Use the existing R1-11 cutover categories and owner entrypoints only; this checklist is preparation, not tenant provisioning or a generic import workflow. Before loading, identify the legal entity, branch, base/transaction currencies, active accounting period and cutoff, approved control-account configuration, document sequence ranges, source system/export timestamp, owner responsible for each mapping, and duplicate/replay policy. Keep source files access-restricted and preserve their checksums and row counts in the cutover record.

Map only fields supported by each existing owner contract. The R1-11 source categories are customers and suppliers; items, units and conversions; opening inventory quantity and cost; AR and AP open items; GL opening balances; cash and bank opening books; tax identifiers/configuration; user roles; and document sequences. Record the actual supported columns and required fields from the selected owner template/API before importing; reject unknown columns, invalid references, duplicate business keys and cross-entity rows according to that owner's validation contract. Do not invent a universal CSV schema. A repeated import must use the owner's idempotency/replay behavior or be blocked before it can create duplicate financial or stock facts.

At the same legal entity, currency, cutoff and immutable control configuration, reconcile source counts and values to owner-persisted results. Tie AR/AP open items to their Ledger control movements; opening GL to balanced journals; cash/bank books to exact Treasury-referenced Ledger lines; and stock quantity/value to confirmed owner movements and inventory valuation. Verify document sequences and tax identifiers without asserting statutory approval. Test one representative supported transaction and its settlement/correction path where the R1-02 evidence does not already cover it; do not repeat accepted R1-02 campaigns. Any mismatch is a cutover stop with owner and source-row evidence, never a balancing journal or direct database correction. Close with named finance, operations and customer-admin handovers, open exceptions, permissions, backup/restore reference, monitoring access and acceptance timestamp.

## Local REL-3 evidence boundary

The repository contains accepted database-only PITR/recovery evidence and accepted local monitoring/alert delivery evidence. Those results remain valid for their tested inputs. Docker is unavailable in the current environment, so no new container-backed restore, stack startup, outage drill, rule runtime test or deployment measurement is claimed here. Production storage/backup scheduling, off-host copies, secret escrow, real alert recipients, measured capacity, approved retention, on-call coverage and owner-approved RPO/RTO/SLO remain pending.
