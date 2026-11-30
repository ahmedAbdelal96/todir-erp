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

The hardened Analysis mixed-load harness was corrected after review of benchmark-only request generation, endpoint mix, row-version selection and overlap proof. The accepted repetitions used a fresh disposable PostgreSQL 18 database set, Release API/worker outputs, canonical seeded template, no compatibility SQL, 24-request warm-ups, 240 measured requests per scenario, operational concurrency 8, Analysis concurrency 4, mixed read plus safe preview requests, API/database/load-generator/resource sampling and explicit worker recovery. These are local pilot observations, not Analysis capacity certification.

| Run | Profile | Requests | Result |
|---|---|---:|---|
| Diagnostic | Small corrected-harness smoke, concurrency 4 | 10 per scenario | 0 request errors; payload, active-party and overlap instrumentation verified |
| Controlled load | Two reordered A–E repetitions, concurrency 8, 20,000 synthetic open items | 240 per scenario | 1,200/1,200 operational requests per run; zero errors, zero lock waits; p50/p95/p99 measured; worker recovery completed |

Representative accepted observations and the full per-scenario values are recorded in [mixed-load.md](mixed-load.md) and [mixed-load-results.json](mixed-load-results.json). The accepted runs reached zero lock waits, PostgreSQL sampled connections of `17–29`, active sessions `1–2`, Docker PostgreSQL peak CPU up to `593.26%`, and API peak working sets up to `320.39 MiB`. Percentiles varied with scenario order and shared-host contention, so they are not capacity limits or SLOs.

Durable platform benchmark artifacts are in `benchmark/diagnostic/` and `benchmark/load/`. The corrected Analysis harness and exact observations are in [mixed-load.md](mixed-load.md) and [mixed-load-results.json](mixed-load-results.json). The harness reports Development Seed size plus `20,000` synthetic open items for the pilot load; it explicitly excludes production, autoscaling, multi-region, broker contention certification and customer-scale datasets. RabbitMQ startup was separately verified; the matched local comparison recorded broker unavailability and bus stop, while the database-backed worker completed the recovery scenario.

## Final P2 gate review

P2 is accepted for the authorized foundation and Collections Hygiene pilot. Frontend typecheck and the frontend test suite (305/305), localization verification, Analysis/API builds, worker build, PostgreSQL analysis tests (8/8), security tests (7/7), browser acceptance (2/2), frontend production build, frontend architecture boundary checks, module manifest validation, migration-policy validation and API drift checks passed. The two Subledger fixture failures remain explicitly recorded as external reds, not silently converted to green. Production-capacity certification and P3/P4 remain out of scope.

## P3 continuation — 2026-11-29

The P2 record above remains historical evidence for the foundation and initial pilot. Current P3 Collections Pilot engineering verification, including definition-v3 gross/signed receivable semantics, RepeatableRead owner/source consistency, fresh migration and Development Seed, runtime security, browser evidence, and repeated controlled load results, is recorded in [collections-business-acceptance.md](collections-business-acceptance.md), [collections-financial-consistency-correction.md](collections-financial-consistency-correction.md) and their machine-readable companions. The current engineering disposition is `READY_FOR_FINANCE_OWNER_APPROVAL`; owner approval and production-capacity certification remain separate gates.
