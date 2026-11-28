# Future-agent handoff

## Current P2 checkpoint — 2026-11-29

The authorized Collections Hygiene slice is implemented and partially verified on `dev`. The canonical disposable database `todir_analysis_reliability_20261128c` completed 288 migrations and Development Seed without compatibility SQL. PostgreSQL Analysis reliability tests passed 5/5, security tests passed 7/7, the real HTTP flow completed a run and recommendation review, and the real-browser Arabic RTL acceptance passed 1/1. See `evidence/collections-acceptance/collections-pilot-evidence.md` and `worker-reliability.md`.

Remaining gates are the unrelated Planning TypeScript errors, three pre-existing Subledger assertions, and production-capacity/matched mixed-load limitations. Do not claim `COMPLETE` or production capacity from Development Seed. RabbitMQ was also verified healthy in an isolated local runtime; PostgreSQL remains the durable Analysis job source.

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
- Capture statistically meaningful p50/p95/p99 only with sample size, errors, concurrency, dataset size and environment.
- Inspect every fresh browser/evidence artifact after the last change.
- Update the pilot specification, acceptance matrix, manifest and checksums in the same commit.
- Stage only task-owned files; preserve untracked user changes; push one commit to `origin/dev` over SSH.

## Non-negotiable prohibitions

No global AI navigation, automatic runs, arbitrary SQL/table exports, cross-module writes, duplicate financial truth, RLS weakening, autonomous business command, Python/vector/DWH/new broker without a new approved ADR, P1/P2 expansion, or false claim that Development Seed proves production capacity.
