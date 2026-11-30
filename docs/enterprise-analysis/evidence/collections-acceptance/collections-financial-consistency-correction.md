# Collections financial consistency correction evidence

**Verification date:** 2026-11-30  
**Branch:** `dev`  
**Baseline:** `3b5df554420c7308c332a2090fc2418fb574df9b`  
**Scope:** final P3 corrections only; no P1/P4, Decision Recommendation module, Quality rework, production business logic or migration changes.

## Engineering outcome

The Collections analysis read path now opens one bounded PostgreSQL `RepeatableRead`, read-only session and reuses that connection/transaction for every keyset page. The snapshot identity is captured with `txid_current_snapshot()`. Pages are ordered by `(due_date, id)` and the session is bounded to 30 seconds. Cancellation or timeout rolls back and publishes no result. Inserts, settlements and reversals committed after the snapshot are therefore excluded from every page of the same result.

Directory party names are fetched after Subledger extraction through the existing owner capability, in batches of 500. The result watermark records both the Subledger snapshot and the Directory read time; the implementation does not claim a cross-module atomic snapshot. Stable evidence identity is `source_type|source_item_id`; legacy display references are accepted only when unambiguous.

Definition version 3 separates the financial presentation into:

- gross open debit;
- gross due debit;
- gross overdue debit;
- open credit balance, separately and explicitly non-cash;
- signed net open position;
- signed net due position.

Historical version-2 results remain immutable and are rendered with their original labels and fields. Recommendations remain debit-only and every persisted recommendation reference resolves to supporting evidence.

## Financial and concurrency proof

The analyzer unit suite is `4/4`. It covers future debit plus credit, credit-only source, stable evidence identity when display references collide, and bounded empty-source labelling. The real PostgreSQL consistency test is `1/1` on a freshly migrated/seeded disposable database and concurrently performs an insert, settlement and reversal after page one; all later pages retain the original snapshot, tenant/entity scope and original amounts.

The canonical database was newly created as `todir_p3_final_corrections_20261129` on PostgreSQL 18.6, port `15432`. The command completed `289` ordered scripts from `28` manifests and Development Seed `2026-10-10` without `-PreMigrationSql`. Analysis tests passed `10/10`, including the PostgreSQL persistence tests; security passed `7/7`; Subledger authorization passed `3/3` and the new real snapshot test passed `1/1` after resetting the disposable test role password changed by the security fixture.

## Runtime and browser proof

The real-stack Playwright acceptance passed `2/2` against the disposable database, API, AnalysisWorker and Vite. Fresh screenshots were captured and inspected after the last frontend change:

- `artifacts/analysis-acceptance/real-stack/01-analysis-empty-ready.png`
- `artifacts/analysis-acceptance/real-stack/02-analysis-completed.png`
- `artifacts/analysis-acceptance/real-stack/03-analysis-review-action.png`

The completed Arabic view visibly separates gross debit, due/overdue debit, open credit and signed positions; the warning states current-source and non-cash limits.

## Hardened platform benchmark

The checked-in `platform-performance-benchmark.ps1` ran without `-PreMigrationSql` against a separately labelled disposable PostgreSQL 18.6 container, two API instances for load mode, 100 measured requests per endpoint, warm-up 5, concurrency `1,4,8`, sustained writes, and two independent repetitions. Each controlled run produced `6,600` measured requests, `0` errors and `0` maximum lock waits. Percentiles use the harness nearest-rank method; p99 is measured because every result row has 100 samples.

| Run | p50 range (ms) | p95 range (ms) | p99 range (ms) | throughput range (RPS) | max DB connections | peak API working set | peak PostgreSQL CPU / memory |
|---|---:|---:|---:|---:|---:|---:|---:|
| load A `20261130000534_26452_e377a312` | 18.82–1992.76 | 22.71–2276.18 | 26.97–2337.32 | 0.50–133.14 | 16 | 366.30 MiB | 334.01% / 308.8 MiB |
| load B `20261130002111_19208_957bda7c` | 20.51–1995.62 | 25.50–2079.45 | 29.10–2158.19 | 0.50–110.87 | 17 | 344.64 MiB | 352.47% / 308.6 MiB |

Both runs also recorded API2 peaks of `243.03/162.09 MiB` and `250.99/168.97 MiB` working/private memory respectively. Diagnostic run `20261130000218_42420_d4082799` completed `210/210` requests with zero errors; its five-request rows correctly label p95/p99 as insufficient samples. The benchmark is an operational ERP/API baseline only: Development Seed (`2` tenants, `4` legal entities, `300` parties, `142` open items, `446` product variants, `8` projects), a single local host, no Redis/RabbitMQ workload, and no production-capacity claim.

Raw benchmark JSON/CSV and resource samples remain under the ignored `artifacts/performance/p3-final-corrections-*` directories. The benchmark source commit in the reports is the pre-documentation implementation baseline; the final delivery SHA is reported separately at handoff.

## Acceptance disposition

Engineering gates are complete. The P3 phase is `READY_FOR_FINANCE_OWNER_APPROVAL`, not finance-owner approval: the finance/domain owner must accept the signed display semantics, current-source limitation and explicit cash KPI deferral. Production-scale capacity, historical/branch-capable source contracts, and Payments/Banking cash ownership remain deferred.
