# Analysis Worker Reliability Evidence

**Verification date:** 2026-11-29  
**Database:** `todir_analysis_reliability_20261128c` (fresh disposable PostgreSQL 18 database)  
**Source branch:** `dev`

## Durable job and publication proof

The canonical DbMigrator path applied 288 ordered scripts and Development Seed without `-PreMigrationSql`. The final forward fix owns the retry-attempt numbering correction; the claim function uses `FOR UPDATE SKIP LOCKED`, lease tokens, bounded retry budgets, cancellation recovery, and a separate lease-renewal function. `SaveWorkAsync` fences publication by the current lease and locks the job before inserting an immutable result.

The PostgreSQL integration suite passed 8/8:

- concurrent identical submissions produced one durable run and one `existing=true` response;
- renewal succeeded, an expired lease was reclaimed by a second worker, and stale publication raised `analysis.lease_lost` without an analysis result;
- a retryable failure with `max_attempts=1` ended the job and run as `Failed` without an unbounded retry;
- concurrent workers could not lease the same queued job;
- queued and running cancellation prevented claim/publication and left no partial result;
- a permanent failure did not requeue or publish a result.
- the suite executed against the seeded disposable database as the runtime role, with an administrator connection used only for test cleanup.

## HTTP and runtime proof

Against the same seeded database, the API and separate `AnalysisWorker` completed an explicit Collections Hygiene run. The frontend-compatible `X-Idempotency-Key` contract returned `202`; the run completed after approximately 1.5 seconds in the polling environment. The same key returned `existing=true`. A completed recommendation review returned `204`, while an invalid request returned `400`.

The browser acceptance run passed 2/2 and inspected screenshots under `artifacts/analysis-acceptance/real-stack/`. The result included EGP metrics, party summaries, Arabic RTL labels, recommendations/history/evidence surfaces, no automatic run before the explicit action, idempotency-key protection, English/LTR rendering and mobile overflow checks.

## RabbitMQ boundary

The local RabbitMQ container was healthy (`rabbitmq-diagnostics -q ping`), with vhost `/erp-dev`. With the disposable Development configuration using the container's provisioned password, both API and AnalysisWorker logged `Bus started: rabbitmq://127.0.0.1/%2Ferp-dev`, and the database-backed analysis still completed. RabbitMQ is therefore an optional wake-up/integration path; PostgreSQL remained the source of job truth.

The matched A–E local load evidence is recorded in [mixed-load.md](mixed-load.md). The corrected harness used two reordered repetitions with 240 operational requests per scenario, 24 warm-up requests, operational concurrency 8, Analysis concurrency 4 and 20,000 synthetic open items; every accepted scenario had 240/240 successful operational responses, zero errors and zero lock waits. C, D and E proved active overlap from durable timestamps and worker phase markers. Scenario E killed the worker after `Running`, restarted it and observed `Completed`. This remains a repeatable local pilot measurement, not production-capacity certification.

## Remaining evidence boundaries

- Development Seed is small and synthetic; it does not certify customer-scale throughput.
- The broader Subledger suite is 39/41: two pre-existing performance-fixture assumptions fail; frontend typecheck passes and no Analysis or Subledger production logic was changed to mask unrelated failures.
- No P3/P4 analysis domain or autonomous business action was implemented.
