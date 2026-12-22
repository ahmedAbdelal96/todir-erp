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
