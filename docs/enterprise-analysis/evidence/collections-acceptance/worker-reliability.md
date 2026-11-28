# Analysis Worker Reliability Evidence

**Verification date:** 2026-11-29  
**Database:** `todir_analysis_reliability_20261128c` (fresh disposable PostgreSQL 18 database)  
**Source branch:** `dev`

## Durable job and publication proof

The canonical DbMigrator path applied 288 ordered scripts and Development Seed without `-PreMigrationSql`. The final forward fix owns the retry-attempt numbering correction; the claim function uses `FOR UPDATE SKIP LOCKED`, lease tokens, bounded retry budgets, cancellation recovery, and a separate lease-renewal function. `SaveWorkAsync` fences publication by the current lease and locks the job before inserting an immutable result.

The PostgreSQL integration suite passed 5/5:

- concurrent identical submissions produced one durable run and one `existing=true` response;
- renewal succeeded, an expired lease was reclaimed by a second worker, and stale publication raised `analysis.lease_lost` without an analysis result;
- a retryable failure with `max_attempts=1` ended the job and run as `Failed` without an unbounded retry;
- the suite executed against the seeded disposable database as the runtime role, with an administrator connection used only for test cleanup.

## HTTP and runtime proof

Against the same seeded database, the API and separate `AnalysisWorker` completed an explicit Collections Hygiene run. The frontend-compatible `X-Idempotency-Key` contract returned `202`; the run completed after approximately 1.5 seconds in the polling environment. The same key returned `existing=true`. A completed recommendation review returned `204`, while an invalid request returned `400`.

The browser acceptance run passed 1/1 and inspected screenshots under `artifacts/analysis-acceptance/real-stack/`. The result included EGP metrics, party summaries, Arabic RTL labels, recommendations/history surfaces, and no automatic run before the explicit action.

## RabbitMQ boundary

The local RabbitMQ container was healthy (`rabbitmq-diagnostics -q ping`), with vhost `/erp-dev`. With the disposable Development configuration using the container's provisioned password, both API and AnalysisWorker logged `Bus started: rabbitmq://127.0.0.1/%2Ferp-dev`, and the database-backed analysis still completed. RabbitMQ is therefore an optional wake-up/integration path; PostgreSQL remained the source of job truth.

This is not a production mixed-load certification. The matched platform benchmark remains the recorded Development Seed diagnostic/load baseline: 10 samples in diagnostic mode and 40 samples per row in controlled mode, with p99 labelled insufficient at that sample count. Operational ERP-under-analysis, worker pause/recovery, and large-customer dataset capacity remain unmeasured and are explicitly deferred from a production-capacity claim.

## Remaining evidence boundaries

- Development Seed is small and synthetic; it does not certify customer-scale throughput.
- The full repository gate still has three existing Subledger assertions; frontend typecheck passes and no Analysis production logic was changed to mask unrelated failures.
- No P3/P4 analysis domain or autonomous business action was implemented.
