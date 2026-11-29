# Future-agent handoff

## Current P2 checkpoint — 2026-11-29

P2 foundation and the authorized Collections Hygiene slice are complete on `dev`. The canonical disposable database `todir_analysis_reliability_20261128c` completed 288 migrations and Development Seed without compatibility SQL. PostgreSQL Analysis reliability tests passed 8/8, security tests passed 7/7, the real HTTP flow completed a run and recommendation review, and real-stack browser acceptance passed 2/2. The corrected mixed-load harness completed two reordered A–E repetitions with `240` requests per scenario, zero operational errors, zero lock waits, proven Analysis overlap and successful worker restart recovery. See `evidence/collections-acceptance/collections-pilot-evidence.md`, `worker-reliability.md`, `mixed-load.md`, and `mixed-load-results.json`.

The broader Subledger suite is 39/41 because two pre-existing large-scale fixture assumptions fail; they are recorded as external and were not changed. This does not block the P2 Analysis acceptance. Production-capacity certification and customer-scale datasets remain a later performance mission. RabbitMQ was verified healthy in the isolated smoke runtime, while the matched local load comparison recorded the broker unavailable/degraded path; PostgreSQL remains the durable Analysis job source.

## Startup checklist

1. Confirm branch `dev`, current SHA, worktree status and preserve unrelated changes.
2. Read this README, `CURRENT_STATUS.md`, `DECISION_REGISTER.md`, `ARCHITECTURE_APPROVAL_BRIEF.md`, `PILOT_SPECIFICATION.md`, and the applicable module pack.
3. Confirm the owner decisions remain `APPROVED` in the Decision Register; the 2026-11-28 task authorization is the approval source for this P2 run.
4. Reconcile current manifests, `backend/Api/Program.cs`, `backend/Worker/Program.cs`, effective access, entitlement/lifecycle and DbMigrator. Do not trust illustrative routes as implemented.
5. Revalidate the approved Subledger read contract and temporal semantics against current code.

## Closeout checklist

- Do not modify production business logic to make an Analysis test pass.
- Run migration/seed on a disposable database and verify RLS/authorization with real API and frontend paths.
- Prove no implicit run and idempotent explicit run.
- Prove immutable history, provenance, evidence authorization, retry/lease/cancel/restart and tenant/entity/branch isolation.
- Capture statistically meaningful p50/p95/p99 only with sample size, errors, concurrency, dataset size and environment; label shared-host variance and do not convert local pilot measurements into production capacity claims.
- Inspect every fresh browser/evidence artifact after the last change.
- Update the pilot specification, acceptance matrix, manifest and checksums in the same commit.
- Stage only task-owned files; preserve untracked user changes; push one commit to `origin/dev` over SSH.

## Non-negotiable prohibitions

No global AI navigation, automatic runs, arbitrary SQL/table exports, cross-module writes, duplicate financial truth, RLS weakening, autonomous business command, Python/vector/DWH/new broker without a new approved ADR, P1/P2 expansion, or false claim that Development Seed proves production capacity.
