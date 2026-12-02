# P4-B security, reliability and production-readiness evidence

**Date:** 2026-12-02  
**Scope:** backend-only Analysis security, recovery and operational acceptance. No frontend source or frontend tests were changed.

## Delivered correction

- Analysis admission remains tenant-scoped, bounded and idempotent. A same-actor retry returns the authoritative persisted status; a different actor or membership using the same key receives the generic `analysis.idempotency_conflict` without run identity or status disclosure.
- Invalid history cursors now fail with the public `400 analysis.cursor_invalid` contract instead of an unhandled server error.
- Worker and API lifecycle, readiness and publication checks remain fail-closed; the Analysis worker registers Ledger, pause switches return `analysis.processing_paused`, and persisted failure codes do not expose stack traces.
- The recommendation evidence correction reserves canonical stable identities for every independently selected recommendation, deduplicates overlapping rule matches, and fills the remaining bounded evidence budget with the existing sampling policy. The hard 500-row limit and fail-closed publication validation remain unchanged.
- The database forward fix keeps claim/lease functions unavailable to PUBLIC while retaining the explicit runtime grant. Planning's applied baseline checksum remains historical; the existing forward-fix remains additive.

## P4-B-F final closure evidence — post-change

The final local backend engineering gate is `COMPLETE`. The correction resolves exact idempotent work before pause/capacity admission, re-reads active identity/membership authorization, separates API submission pause from external worker enablement, reports worker readiness from runtime heartbeat, binds cursors to scope, and applies the post-HR cache-scope security forward-fix. No frontend source or public API shape was changed.

Fresh final oracle: `todir_p4bf_final_20261202`, 316 ordered scripts from the current repository, Development Seed, cutoff `2026-12-02`, run `01a23853-bbf3-72bf-a6da-e0508e8b8bf7`. PostgreSQL and HTTP both recorded `Completed/Completed`; gross open/due/overdue debit `622,815 EGP`, open credit `30,550 EGP`, signed net open/due `592,265 EGP`, 39 evidence rows, 35 recommendations, and zero unresolved recommendation evidence references. HTTP run/result/evidence/recommendations were `200`; cross-tenant result was `403`; malformed cursor was `400`; and repeated evidence cursor retrieval was stable.

Operational pause proof: with submissions paused and worker disabled, the exact authorized retry returned `202 existing=true` and stored `Queued` status; a new key returned `503 analysis.processing_paused`; the same key with a changed `DueBefore` returned `409 analysis.idempotency_conflict`. Worker readiness was `503` while disabled and `200` after restart with the enabled loop; the queued run then completed exactly once. The API worker flag is therefore not used as a cluster-wide admission signal.

Redis/PostgreSQL acceptance passed `12/12` after applying `hr-forward-fix-cache-scope-security-z.sql`; this includes tenant/permission isolation, stale-fill and out-of-order invalidation behavior, concurrent cold-fill coalescing, loader recovery and rejected cross-tenant/unapproved revision writes. The migration was applied without rewriting existing journals.

Matched performance rerun artifact: `artifacts/performance/analysis-mixed-load/ea-p4bf-repeat-c/analysis-mixed-load-20261202213907_30352_5a760876.json`. Scenario C used 120 measured requests at concurrency 8, 20,427 source facts and a concurrent worker: zero errors, 40.63 RPS, p50/p95/p99 `189.16/250.35/269.17 ms`, zero lock waits, 500 evidence rows and zero unresolved references. Historical P99 values `496.76`, `774.95` and `3304.93 ms` remain preserved; local budgets are p95 ≤500 ms, p99 ≤1000 ms, zero errors and zero sampled lock waits, with no production-capacity claim.

Final post-change gates: Analysis `19/19`; Redis `12/12`; Security `7/7`; Architecture `23/23`; serial `dotnet build backend/Backend.sln -c Release --no-restore -m:1` `0` warnings/`0` errors. The first Analysis rerun after SecurityTests was invalidated by that fixture's temporary `erp_app` password change; resetting the disposable role and rerunning produced the reported `19/19` result.

## Regression fixture and selection proof

The independent deterministic fixture contained 603 high-value overdue items, three overlapping rule matches, and nine smaller eligible partially settled items. Existing approved rule-local limits selected 100 overdue and 12 partial-settlement recommendations. Their canonical identities produced 109 distinct mandatory evidence identities. Repeated selection was identical, the persisted evidence set was 500 unique rows, and every selected recommendation had persisted evidence. No financial formula, threshold, historical result or public API shape changed.

## Recovery and runtime evidence

| Gate | Result |
|---|---|
| Fresh template0 DbMigrator and Development Seed | PASS — `todir_p4br_oracle_20261202`; 314 ordered scripts from 29 manifests; Development Seed Ready `2026-10-10` |
| Clean Development Seed API/AnalysisWorker oracle after the last source change | PASS — run `01a23696-fa56-7ac6-b663-ae78f7506a80` reached `Completed`; six definition-v3 metrics; 39 evidence; 35 recommendations; HTTP result/resource reads succeeded |
| Financial oracle | PASS — gross open/due/overdue debit **622,815 EGP**; open credit **30,550 EGP**; signed net open/due **592,265 EGP** |
| RabbitMQ connected startup | PASS — broker ping and local alarms passed; API and AnalysisWorker buses started on `/erp-dev`; API, AnalysisWorker and operational Worker readiness returned `200` |
| RabbitMQ interruption/recovery | PASS — the broker was stopped and restarted; ping passed and API/AnalysisWorker readiness recovered to `200`; PostgreSQL job durability remained authoritative |
| Encrypted logical Analysis backup | PASS — backup `backup-2a6b48b324d14076a53f9d0adcaadb0b`, PostgreSQL 18.6, AES-256-GCM, SHA-256 `724fbe95b542a733929e1ec9fe1d3463b080859fc415894061bf0e6cfe968a91`, 6.22 seconds |
| Isolated restore verification | PASS — disposable labelled PostgreSQL target, `recovery_verify_a4b20261202`, 29.28 seconds; manifest/checksum, tenant count 2 and 771 FORCE RLS tables verified |
| Post-restore migration/runtime | PASS — DbMigrator re-applied/verified 314 scripts; API `/health/ready` returned `200` using restored `erp_app` credentials |
| Restored Analysis population | PASS — 51,002 history rows across two tenant/legal-entity scopes, 39 evidence rows, 35 recommendations, one result and one review; `erp_app` is non-superuser, non-createdb and `rolbypassrls=false` |
| History cursor population | PASS WITH BOUNDED SCOPE — 50,001-row original scope traversed in 501 pages of 100 with unique identities; a newer concurrent insert was excluded from the in-progress backwards cursor snapshot as intended; malformed cursor returned `400` |
| Actor-safe idempotency | PASS — Analysis PostgreSQL suite includes the cross-actor disclosure regression |

The 51,002-row recovery population is a storage, migration, RLS, bounded-history and cursor proof. Only the real Development Seed run carries the complete result/evidence/recommendation/review graph; synthetic history rows intentionally do not claim fabricated financial results.

## Verification commands and results

| Command | Result |
|---|---|
| `pwsh -NoProfile -File backend/DbMigrator/Database/pitr-recovery-drill.ps1 -EvidenceRoot artifacts/recovery-p4br-93edca4573dd417494759962d43dca64` | PASS — logical backup/restore, PITR target, latest archived point, wrong-key/unsafe-target/failed-backup/missing-WAL/corrupt-WAL negatives, runtime RLS and restored API health |
| `dotnet test backend/Tests/Modules/Analysis/AnalysisTests.csproj --configuration Release --no-restore --verbosity minimal` | PASS — 18/18 |
| `dotnet test backend/Tests/Security/SecurityTests.csproj --configuration Release --no-restore --verbosity minimal` | PASS — 7/7 |
| `dotnet test backend/Tests/Architecture/ArchitectureTests.csproj --configuration Release --no-restore --verbosity minimal` | PASS — 23/23 |
| `dotnet build backend/Backend.sln --configuration Release --no-restore -m:1` | PASS — 0 warnings, 0 errors |
| Real API + AnalysisWorker + RabbitMQ runtime | PASS — connected startup, interruption/recovery, durable `202`, `Queued → Completed`, result/evidence/recommendation reads |
| Real restored API runtime | PASS — `/health/ready` `200` on isolated restored database |

## Operational controls and observability

The accepted operational path is documented in [analysis-recovery.md](../../../runbooks/analysis-recovery.md), [database-restore.md](../../../runbooks/database-restore.md), [rabbitmq-outage.md](../../../runbooks/rabbitmq-outage.md), [deploy.md](../../../runbooks/deploy.md), and [rollback.md](../../../runbooks/rollback.md). Analysis phase logs emit bounded `ANALYSIS_PERF` events for claim, extraction, calculation and publication; queue status, retry/failure code, readiness, broker health and database checks remain the authoritative operational signals. Redis invalidation was unavailable on this local host during the operational Worker run; PostgreSQL remained authoritative and this did not block Analysis API/worker acceptance.

## Remaining limitations / non-claims

- This is not production-capacity certification or a contractual RPO/RTO. The large-history proof is bounded to 51,002 persisted run rows; it does not fabricate 51,002 financial result graphs.
- The local authorization proof covers the existing backend permission/RLS gates and actor-safe idempotency. A complete production role matrix, membership revocation exercise and external identity-provider recovery remain operational follow-up.
- Deployment rollback was documented and compatibility-checked locally, but a production release rollback was not executed against infrastructure outside the repository's disposable environment.
- Redis was unavailable to the existing operational Worker on this host; its invalidation path is explicitly best-effort because PostgreSQL is authoritative.
- Finance/domain owner approval for signed display semantics and the cash KPI deferral remains outstanding. P4-C and P5 were not started.
