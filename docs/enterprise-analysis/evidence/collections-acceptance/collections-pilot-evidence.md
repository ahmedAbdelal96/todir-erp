# Collections Hygiene Foundation — Acceptance Evidence

**Status:** `NOT COMPLETE` for production-capacity certification; the local implementation evidence below is complete for the authorized foundation and first vertical slice, subject to the documented limits.

## Scope and ownership

This evidence covers only the approved .NET Analysis foundation and the Collections Hygiene vertical slice. Analysis reads receivables through the Subledger public capability; it does not write financial truth, change Quality behavior, or implement future analyses/recommendations. The separate `AnalysisWorker` owns bounded job execution and the API owns request admission, idempotency, lifecycle and review commands.

## Canonical disposable migration and seed

- Database: `todir_analysis_accept_20261128b` on PostgreSQL 18.6, Docker host port `15432`.
- Command: `dotnet run --project backend/DbMigrator/DbMigrator.csproj -c Release -- --seed development`.
- Connection: fresh database, `postgres` administrator, Development environment; no `-PreMigrationSql`.
- Result: `284` ordered scripts from `28` module manifests; Development Seed Ready `2026-10-10`.
- Seeded proof: Atlas and Delta tenants, each with `71` Subledger open items; Analysis entitlement and permissions were present after the canonical rerun.
- The migration was repeated on the same disposable target to verify idempotent history and seed behavior.

## Runtime proof

API and the separate Analysis Worker ran from Release output against the same disposable database. RabbitMQ was unavailable on the local machine; the platform bus stopped with its existing broker-unavailable warning, while the API and Analysis Worker remained healthy and the database-backed analysis path executed successfully.

| Check | Result |
|---|---|
| API `/health` | `200` |
| Worker `/health/live` | `200` |
| Definitions | `200`; Collections Hygiene definition returned |
| Start run | `202`; explicit idempotency key |
| Worker completion | `Queued → Running → Completed` |
| Result | `200`; EGP open/overdue metrics, source watermark and cutoff returned |
| Evidence | `200`; bounded evidence page returned |
| Same idempotency key and same request | `202`, `existing=true` |
| Same idempotency key and different request | `409`, `analysis.idempotency_conflict` |
| Cross-tenant result read | `403` |
| Unauthenticated analysis read | `401` |

The accepted run used Atlas main legal entity and the current UTC cutoff. The result contained `39` EGP open/overdue items totaling `653,365`, with immutable evidence rows and reviewable recommendation rows. This is a Development Seed observation, not a customer financial conclusion.

## Security and persistence checks

All Analysis tables use tenant RLS and `FORCE ROW LEVEL SECURITY`; results, evidence and recommendation reviews are immutable by trigger. The worker claim function is `SECURITY DEFINER` and owned by `erp_dispatcher`; its dispatcher grants are limited to the claim path. API run reads are checked against the run legal entity and either history permission or the requesting actor's own run permission.

Focused unit proof:

```text
dotnet test backend/Tests/Modules/Analysis/AnalysisTests.csproj --no-restore
Passed: 2, Failed: 0, Skipped: 0
```

Existing runtime security proof on the same disposable database:

```text
dotnet test backend/Tests/Security/SecurityTests.csproj --no-restore
Passed: 7, Failed: 0, Skipped: 0
```

The broader Subledger integration suite ran with `38/41` passing. Three existing baseline assertions failed in the seeded disposable run (control-total fixture variance and latency/auto-apply expectations); they are not attributed to Analysis and remain a blocker for claiming a clean full ERP acceptance gate.

## Performance evidence and limits

The hardened platform harness was run after fixing a benchmark-only PowerShell scalar-array defect. Both runs used a fresh disposable PostgreSQL 18 container, canonical migration and seed, no compatibility SQL, warm-ups, concurrency levels, API/database/resource sampling and two API instances for load mode.

| Run | Profile | Requests | Result |
|---|---|---:|---|
| Diagnostic | 10 samples per row, concurrency 2 | 10 per endpoint row | 0 request errors; p95/p99 correctly labelled insufficient |
| Controlled load | 40 samples per row, concurrency 1/4/8, sustained writes, 2 API instances | 40 per endpoint row | 0 request errors; p50/p95 measured; p99 insufficient at 40 samples |

Representative controlled-load observations: Subledger party exposure at concurrency 8 was `p50 75.41 ms / p95 106.51 ms / p99 insufficient`, RPS `73.31`; peak sampled PostgreSQL connections `15`, active sessions `7`, sampled lock waits `5`; Docker PostgreSQL peak CPU `309.27%` and memory `3.25%`; primary API peak working set `357.77 MiB` and private memory `247.04 MiB`. These are platform baseline observations, not Analysis capacity certification.

Durable benchmark artifacts are in `benchmark/diagnostic/` and `benchmark/load/`. The harness reports Development Seed size (`2` tenants, `4` legal entities, `300` parties, `142` open items in its independent fresh run) and explicitly excludes production, autoscaling, multi-region, RabbitMQ/Redis contention and large customer datasets.

## Remaining gates

The implementation is not reported as production-complete because the frontend typecheck still has two unrelated Planning test errors (`null` and `undefined` passed where a string is required), and three existing Subledger performance/integrity assertions remain red in the disposable run. The frontend test suite (305/305), localization verification, Analysis build, worker build, focused tests, frontend production build, frontend architecture boundary checks, module manifest validation, migration-policy validation and API drift checks passed.
