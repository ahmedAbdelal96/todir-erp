# Collections Hygiene Foundation — Acceptance Evidence

**Status:** `P2_COMPLETE`; the authorized foundation and Collections Hygiene vertical slice pass their functional, security, runtime, browser and local operational gates. Production-capacity certification remains explicitly deferred.

## Scope and ownership

This evidence covers only the approved .NET Analysis foundation and the Collections Hygiene vertical slice. Analysis reads receivables through the Subledger public capability; it does not write financial truth, change Quality behavior, or implement future analyses/recommendations. The separate `AnalysisWorker` owns bounded job execution and the API owns request admission, idempotency, lifecycle and review commands.

## Canonical disposable migration and seed

- Database: `todir_analysis_reliability_20261128c` on PostgreSQL 18.x, Docker host port `15432`.
- Command: `dotnet run --project backend/DbMigrator/DbMigrator.csproj -c Release -- --seed development`.
- Connection: fresh database, `postgres` administrator, Development environment; no `-PreMigrationSql`.
- Result: `288` ordered scripts from `28` module manifests; Development Seed Ready `2026-10-10`.
- Seeded proof: Atlas and Delta tenants, each with `71` Subledger open items; Analysis entitlement and permissions were present after the canonical rerun.
- The migration was repeated on the same disposable target to verify forward-fix ordering, idempotent history and seed behavior. No `-PreMigrationSql` compatibility workaround was used.

## Runtime proof

API and the separate Analysis Worker ran from Release output against the same disposable database. A final run also used the local RabbitMQ container with its disposable provisioned credentials; both hosts logged a started bus while PostgreSQL remained the durable job source. Earlier degraded polling evidence is retained as proof that analysis does not depend on broker availability.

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
| Frontend-compatible `X-Idempotency-Key` | `202`, followed by `Completed` |
| Recommendation review with current version | `204` |
| Invalid page-size request | `400` |

The accepted run used Atlas main legal entity and the current UTC cutoff. The result contained `39` EGP open/overdue items totaling `653,365`, with immutable evidence rows and reviewable recommendation rows. This is a Development Seed observation, not a customer financial conclusion.

## Security and persistence checks

All Analysis tables use tenant RLS and `FORCE ROW LEVEL SECURITY`; results, evidence and recommendation reviews are immutable by trigger. The worker claim function is `SECURITY DEFINER` and owned by `erp_dispatcher`; its dispatcher grants are limited to the claim path. API run reads are checked against the run legal entity and either history permission or the requesting actor's own run permission.

Focused and PostgreSQL proof:

```text
dotnet test backend/Tests/Modules/Analysis/AnalysisTests.csproj --no-restore -c Release --logger "console;verbosity=minimal"
Passed: 8, Failed: 0, Skipped: 0
```

Existing runtime security proof on the same disposable database:

```text
dotnet test backend/Tests/Security/SecurityTests.csproj --no-restore
Passed: 7, Failed: 0, Skipped: 0
```

The browser acceptance suite passed `2/2` against the real Vite/API/PostgreSQL/AnalysisWorker stack. Fresh screenshots were visually inspected at `artifacts/analysis-acceptance/real-stack/`. The page proved authorized navigation, no automatic run, explicit run, completed result, history/evidence pagination, idempotency protection and recommendation surface in Arabic RTL, plus English/LTR and mobile overflow checks. The broader Subledger integration suite is `39/41`; two pre-existing large-scale fixture assertions fail because the disposable seed does not provide the dedicated scale fixtures. They are unrelated to Analysis and were not modified.

The separate reliability record is [worker-reliability.md](worker-reliability.md).

## Performance evidence and limits

The hardened platform harness was run after fixing a benchmark-only PowerShell scalar-array defect. Both runs used a fresh disposable PostgreSQL 18 container, canonical migration and seed, no compatibility SQL, warm-ups, concurrency levels, API/database/resource sampling and two API instances for load mode. These platform baselines remain valid for platform regression comparison; they are not Analysis capacity certification.

| Run | Profile | Requests | Result |
|---|---|---:|---|
| Diagnostic | 10 samples per row, concurrency 2 | 10 per endpoint row | 0 request errors; p95/p99 correctly labelled insufficient |
| Controlled load | 40 samples per row, concurrency 1/4/8, sustained writes, 2 API instances | 40 per endpoint row | 0 request errors; p50/p95 measured; p99 insufficient at 40 samples |

Representative controlled-load observations: Subledger party exposure at concurrency 8 was `p50 75.41 ms / p95 106.51 ms / p99 insufficient`, RPS `73.31`; peak sampled PostgreSQL connections `15`, active sessions `7`, sampled lock waits `5`; Docker PostgreSQL peak CPU `309.27%` and memory `3.25%`; primary API peak working set `357.77 MiB` and private memory `247.04 MiB`. These are platform baseline observations, not Analysis capacity certification.

Durable platform benchmark artifacts are in `benchmark/diagnostic/` and `benchmark/load/`. The matched Analysis harness and exact observations are in [mixed-load.md](mixed-load.md). The harness reports Development Seed size plus `20,000` synthetic open items for the pilot load; it explicitly excludes production, autoscaling, multi-region, broker contention certification and customer-scale datasets. RabbitMQ startup was separately verified; the matched local comparison recorded broker unavailability and bus stop, while the database-backed worker completed the recovery scenario.

## Final P2 gate review

P2 is accepted for the authorized foundation and Collections Hygiene pilot. Frontend typecheck and the frontend test suite (305/305), localization verification, Analysis/API builds, worker build, PostgreSQL analysis tests (8/8), security tests (7/7), browser acceptance (2/2), frontend production build, frontend architecture boundary checks, module manifest validation, migration-policy validation and API drift checks passed. The two Subledger fixture failures remain explicitly recorded as external reds, not silently converted to green. Production-capacity certification and P3/P4 remain out of scope.
