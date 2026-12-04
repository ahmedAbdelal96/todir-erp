# P5-SALES-05 — Sales performance matrix

**Executed:** 2026-12-04 after the final Sales backend change.  
**Harness:** `backend/Tests/Performance/sales-analysis-performance-matrix.ps1`.  
**Stack:** disposable PostgreSQL clones from `todir_sales03r_20261203`, Release API, separate Release AnalysisWorker, real authenticated HTTP submission and persisted publication. No shared business database or volume was reset.

## Final conservative local envelope — 2026-12-04

Historical artifact: `artifacts/performance/sales-analysis/20261204125636_e97a6d55`. It was executed under the former 100,000 setting and is retained for diagnostics only; it is not evidence that the frozen 10,000-fact baseline accepts the 10,497-fact row.

| Generated invoice documents | Current / previous | Invoice documents / lines | POS documents / lines | Actual facts | Completion ms | Evidence | Unresolved |
|---:|---:|---:|---:|---:|---:|---:|---:|
| 1,000 | 500 / 500 | 1,005 / 1,054 | 2 / 2 | 1,056 | 1,824.94 | 500 | 0 |
| 5,000 | 2,500 / 2,500 | 5,005 / 5,250 | 2 / 2 | 5,252 | 2,331.77 | 500 | 0 |
| 10,000 | 5,000 / 5,000 | 10,005 / 10,495 | 2 / 2 | 10,497 | 3,983.77 | 500 | 0 |

The historical run configured a 100,000 total-run fact limit. A separate real API/Worker rejection artifact, `artifacts/performance/sales-analysis/20261204125811_83538d08`, configured 500 and observed 1,056 facts; the run failed closed before any result, evidence or recommendation rows were published. Each successful row also exercised cancellation control; the first control completed and the second returned HTTP 202 and reached `Cancelled`. The current supported local setting is 10,000 facts; these historical measurements do not certify 100k capacity or production performance.

## Historical matrix result under former 100,000 setting

The run artifact is `artifacts/performance/sales-analysis/20261204011849_432a1dcb/sales-analysis-performance-20261204011849_432a1dcb.json`.

| Population | Current / previous | Returns | Unknown origin | Ack ms | Completion ms | Worker CPU ms | Peak WS MiB | Evidence | Recommendations | Unresolved |
|---:|---:|---:|---:|---:|---:|---:|---:|---:|---:|---:|
| 1,000 | 500 / 500 | 1 | 250 | 179.05 | 1,798.69 | 1,031.25 | 118.11 | 500 | 7 | 0 |
| 10,000 | 5,000 / 5,000 | 10 | 2,500 | 167.50 | 3,403.08 | 2,937.50 | 144.20 | 500 | 7 | 0 |
| 20,000 | 10,000 / 10,000 | 20 | 5,000 | 198.79 | 4,472.55 | 3,781.25 | 161.11 | 500 | 7 | 0 |
| 50,000 | 25,000 / 25,000 | 50 | 12,500 | 170.30 | 19,843.26 | 14,515.62 | 223.17 | 500 | 7 | 0 |
| 100,000 | 50,000 / 50,000 | 100 | 25,000 | 163.14 | 92,212.24 | 60,953.12 | 336.20 | 500 | 7 | 0 |

Every row reached `Completed` through the actual API/worker path under the former setting. The fixture used multiple source modules, two currencies, multiline invoices, comparison periods and credit-note relationships. Each run persisted one result, exactly 500 evidence rows, seven recommendations and zero unresolved recommendation evidence references. The bounded source query plan was captured with `EXPLAIN (ANALYZE, BUFFERS)`; this historical 100,000 run is not an accepted current capacity or local baseline.

The worker emitted separate `ANALYSIS_PERF` phases for `job-claimed`, `extraction-completed`, `aggregation-completed`, `selection-completed`, `evidence-completed`, `publication-started` and `publication-completed`. The 1,000-row control submitted two real runs with worker concurrency 2 and requested cancellation on the second: first `Completed`, second `Cancelled`, cancel response `202`, `CancellationRequested=true`.

## Interpretation and limits

- These are local disposable measurements, not a production SLA or capacity certification.
- Acknowledgement remained approximately 161–199 ms; completion grew to 92.2 s at the 100,000 boundary. The result is operationally bounded but not a claim that the current implementation is suitable for arbitrary production-scale Sales history.
- The source reports a read-session population boundary and bounded fingerprint. It intentionally does not claim a durable change watermark because the owner contract does not provide one.
- Query plans, row counts, currencies, warnings, worker resources, publication counts, cancellation and concurrency are retained in the JSON artifact. RabbitMQ was not required for this database-backed polling acceptance path.

## Targeted closure measurement correction — 2026-12-04

The table above is retained as the previously completed bounded artifact, but its `Population` label was ambiguous: it was the number of generated invoice documents, not the complete source fact population. The harness now records `GeneratedInvoiceDocuments`, `GeneratedCurrentDocuments`, `GeneratedPreviousDocuments`, `GeneratedReturnDocuments`, `GeneratedUnknownOriginDocuments`, `InvoiceDocuments`, `InvoiceLines`, `PosDocuments`, `PosLines`, and `Facts`, plus inclusive current/comparison period bounds and the total source workload.

The calibrated repetition used the real Release API/AnalysisWorker and a disposable clone at 50,000 generated invoice documents, then 100,000 generated invoice documents. The 50k worker phases reached publication; the 100k phases reached extraction, aggregation, selection and evidence, after which the local PostgreSQL service became unresponsive and lease/publication operations timed out. The run was stopped and no partial result was accepted. This is the measured local operating-envelope boundary and explains the nonlinear completion growth; it is not a production capacity claim. A clean repeat after PostgreSQL recovery is still required before treating 50k as a retained calibrated publication result.

The supported local envelope therefore remains: the earlier 1k–100k artifact is bounded historical evidence only; the current source/period contract is `DocumentDate`, current `2026-12-01..2026-12-03` inclusive and comparison `2026-11-28..2026-11-30` inclusive; source workload must be read from the new document/line/fact fields, not from the generated-document count.

## Local recovery follow-up — 2026-12-04

After PostgreSQL recovery, a fresh local attempt used the same real Release API/AnalysisWorker path and mixed invoice/POS fixture at 1k, 10k and 20k. Worker logs reached publication for all three sizes, including separate extraction, aggregation, selection, evidence and publication phases. The harness stopped before serializing a complete report when free disk fell to approximately 492MB; therefore this follow-up is **NOT ACCEPTED as a matrix pass** and reports no new capacity number. The earlier 1k–100k JSON remains the only retained bounded matrix artifact, with generated documents, invoice/line/POS/fact counts and period bounds explicitly separated. No production capacity claim is made.

## P6 final repeated real-stack matrix — 2026-12-04/05

The final candidate was rerun through the real Release API and AnalysisWorker after the last source/analyzer changes. The authoritative artifact is `artifacts/performance/sales-analysis/20261204-final/sales-analysis-performance-20261204205211_18a21348.json`; the two independent repetitions are `20261204-corrected-repetition-a` and `20261204-corrected-repetition-b`. Every accepted row reached `Completed`, published one result, exactly 500 evidence rows, and zero unresolved recommendation references. The 1,000-row control ran two concurrent jobs: one `Completed`, one `Cancelled`, cancellation HTTP `202`, with `CancellationRequested=true`.

| Generated documents | Actual facts | Ack A / B / final ms | Completion A / B / final ms | Peak WS final | Private final | CPU final ms | Recommendations final | Unresolved |
|---:|---:|---:|---:|---:|---:|---:|---:|---:|
| 1,000 | 1,056 | 181.59 / 169.58 / 165.47 | 2,341.34 / 2,326.29 / 2,881.62 | 127.36 MiB | 52.33 MiB | 1,406.25 | 6 | 0 |
| 10,000 | 10,497 | 169.89 / 166.69 / 156.63 | 4,491.11 / 4,487.49 / 4,492.89 | 158.93 MiB | 83.01 MiB | 3,093.75 | 6 | 0 |
| 50,000 | 52,457 | 226.46 / 170.24 / 177.71 | 19,232.37 / 18,093.33 / 18,665.16 | 226.54 MiB | 155.70 MiB | 3,656.25 | 0 | 0 |
| 100,000 | 104,907 | — / — / 163.53 | — / — / 78,407.02 | 303.75 MiB | 254.78 MiB | 6,203.12 | 0 | 0 |

These figures are repeatable local workload evidence, not a production SLA. They include realistic multiline invoices, corrections, unknown-origin rows, two currencies, POS inclusion/exclusion, evidence reservation, resource capture, query plans, cancellation, and concurrent worker control. The 100,000 row has one final measurement rather than two repetitions because the calibrated repetition sizes intentionally stopped at 50,000; no unsupported repeat is implied. RabbitMQ was unavailable during the polling path, and the worker/API path remained PostgreSQL-backed as designed for this acceptance run.
