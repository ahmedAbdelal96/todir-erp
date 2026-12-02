# Analysis recovery and rollout

This runbook covers the backend Analysis job path only. It does not authorize a new analytical capability, a frontend change, or a production database overwrite.

## Safe rollout

1. Select one immutable `dev` commit and record the API, AnalysisWorker, DbMigrator and schema versions.
2. Run the Release build, ArchitectureTests, SecurityTests, Analysis PostgreSQL tests, and the Development Seed oracle before promotion.
3. Apply migrations only through DbMigrator. Start the API and AnalysisWorker with the same release and verify `/health/ready` on both hosts.
4. Confirm RabbitMQ credentials/vhost, publisher confirms, consumer acknowledgements, PostgreSQL job status, and the Analysis phase logs before opening traffic.
5. Keep `TODIR_ANALYSIS_SUBMISSIONS_ENABLED` and `TODIR_ANALYSIS_WORKER_ENABLED` available as independent kill switches. A disabled path must return `analysis.processing_paused` or readiness `503`; it must not publish partial results.

## RabbitMQ interruption

Stop new submissions if the broker is unavailable. Do not delete PostgreSQL jobs or outbox rows and do not manually republish messages. Restore the broker, verify `rabbitmq-diagnostics -q ping` and local alarms, then restart or allow the API/worker bus to reconnect. Confirm API and AnalysisWorker readiness, durable queued status, and one terminal result after recovery. PostgreSQL remains the durable Analysis job source.

## Database recovery

Use `backend/DbMigrator/Database/backup.ps1` with an environment-provided AES-256-GCM key and retain its verified manifest and SHA-256. Restore only into a new PostgreSQL container carrying the disposable recovery labels using `restore-verify.ps1 -AllowDisposableRestore`; never overwrite a shared `todir-postgres-*` container or protected database. Bootstrap the runtime roles required by the restore target, run DbMigrator, verify migration checksums, tenant/RLS posture, Analysis counts, and `/health/ready`, then reconcile Outbox/Inbox and idempotency identities before resuming workers.

The accepted local drill on 2026-12-02 restored a 51,002-run Analysis history into `recovery_verify_a4b20261202`, applied 314 scripts from 29 manifests, retained 39 evidence rows, 35 recommendations, one result and one review, and verified 771 FORCE RLS tables. The encrypted logical backup took 6.22 seconds and restore verification took 29.28 seconds on the shared development host. These are recovery evidence, not an RPO/RTO commitment.

## Rollback and stop criteria

Rollback to the previous immutable application release only when the database schema is backward-compatible with that release. Do not roll back migrations by deleting journal rows or restoring over the primary. Stop and preserve evidence for checksum drift, failed readiness, missing/corrupt WAL, invalid encryption key, tenant/RLS failure, duplicate publication, or a result/evidence/recommendation count mismatch. Resume only after a new isolated verification target passes.

## Final backend closure checks

Before reopening Analysis traffic, verify that an exact retry of a known authorized request returns its persisted run even when submissions are paused. Verify that a new idempotency key is rejected while paused, a changed request hash returns a generic conflict, and the worker readiness endpoint is `503` until the enabled worker loop has produced a recent heartbeat. Do not use an API-process configuration value as proof that a separately hosted worker is running.

For the approved Development Seed cutoff `2026-12-02`, the final local oracle is gross open/due/overdue debit `622,815 EGP`, open credit `30,550 EGP`, signed net open/due `592,265 EGP`, 39 evidence rows and 35 recommendations. The final bounded run also requires zero unresolved evidence links. These values are reconciliation gates for the approved fixture, not production capacity or financial approval.

