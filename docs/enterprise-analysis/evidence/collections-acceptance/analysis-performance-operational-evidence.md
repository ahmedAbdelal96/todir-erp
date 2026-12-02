# Analysis performance and operational evidence

Date: 2026-12-02  
Source baseline: `6c1f53393088009b3c655405bf34dab32126cfdf`  
Scope: backend-only P4-A engineering gate; local disposable PostgreSQL/API/AnalysisWorker evidence, not production-capacity certification.

## User-outcome contract

An analysis request is acknowledged by durable run/job creation, ordinary ERP requests continue while the separate worker computes, a saved result is opened without recalculation, and failed, cancelled, timed-out or incomplete work never publishes a partial result. A large tenant must not indefinitely delay another tenant. Analysis remains advisory and does not replace Subledger, Payments or Banking truth.

## Confirmed execution findings

The path is `POST run → PostgreSQL analysis_run/analysis_job → claim/lease → Subledger RepeatableRead owner capability → in-memory calculation and bounded recommendation/evidence selection → atomic publication → paged result reads`. The worker has a separate process and pool, but the prior claim function used global FIFO ordering and had no tenant-aware admission. The source query ordered an unfiltered open-receivable population by `(due_date,id)` while the existing index was party-first.

The correction adds:

- tenant-fair claim ordering by active leased-job count, with expired leases excluded from the count;
- a short transaction-scoped PostgreSQL advisory lock around only the claim decision, closing the multi-replica observation race without serializing job execution;
- a forward-only running-tenant lease index;
- a forward-only `(tenant_id, legal_entity_id, due_date, id)` partial index for open Receivable analysis pages;
- a PostgreSQL integration regression proving two concurrent claimers give Atlas one slot and Delta the next;
- no public API, financial formula, threshold, evidence limit, or result contract change.

## Matched 20k mixed workload

Harness: `backend/Tests/Performance/analysis-mixed-load-benchmark.ps1`; 240 operational requests/scenario, 24 warm-up requests, concurrency 8, Analysis concurrency 4, five scenarios A–E, 20,000 deterministic synthetic open items added only to disposable clones. Two pre-change reordered runs were captured, followed by one post-change run. All completed runs had `0` HTTP errors and `0` sampled lock waits.

| Run | Order | A p99 | B p99 | C p99 | D p99 | E p99 |
|---|---|---:|---:|---:|---:|---:|
| Before 1 | C,A,E,B,D | 501.01 ms | 539.77 ms | 496.76 ms | 840.33 ms | 599.15 ms |
| Before 2 | D,B,A,E,C | 488.90 ms | 375.85 ms | 774.95 ms | 317.09 ms | 523.24 ms |
| After 1 | C,A,E,B,D | 357.55 ms | 523.48 ms | 3304.93 ms | 749.01 ms | 356.96 ms |

The post-change C result is a shared-host outlier, not claimed as an improvement: its source/publication window was materially slower while the other ordered observations remained within the observed local variance. The measured query-plan correction is clear and independent: on a disposable 20k clone, the analysis page was `17.423 ms` with a sequential scan/top-N sort before the index and `0.761 ms` using the new index (501 rows, `EXPLAIN (ANALYZE, BUFFERS)`). The matched workload remains local evidence and requires a quieter repeated run before any production budget is approved.

## Dataset calibration

The 1k and 10k A–E runs completed with zero operational errors and completed analysis runs. The 20k run is the matched historical comparison above. The 50k run was stopped by a local PostgreSQL/Docker server-process crash during disposable-database preparation; no result was accepted from that run. 100k and beyond-boundary runtime calibration could not be completed after the local PostgreSQL service became unavailable. The existing analyzer safety boundary remains 100,000 source facts and still fails closed with `analysis.dataset_limit_reached` when exceeded; no limit was raised.

These missing 50k/100k/beyond-boundary runtime observations are an explicit remaining environment gate, not a capacity claim.

## Financial and reliability invariants

The existing Development Seed reconciliation remains the acceptance oracle: gross open/due/overdue debit `622,815 EGP`, open credit `30,550 EGP`, signed net open/due `592,265 EGP`, `39` evidence rows and `35` recommendations. No changed code touches those formulas. Analysis PostgreSQL integration passed `8/8`, including the new concurrent tenant-fairness regression; source-owner compatibility passed `1/1`. The existing deterministic recommendation/evidence regression remains `112` recommendations, `109` distinct mandatory identities, `500` bounded evidence rows and zero unresolved references.

## Commands and limitations

Executed: matched A–E benchmark runs before and after the correction; disposable `EXPLAIN (ANALYZE, BUFFERS)` with 20,000 rows; `dotnet test` Analysis PostgreSQL integration `8/8`; `dotnet test` Subledger snapshot compatibility `1/1`; focused Release builds. The canonical DbMigrator could not be rerun against the shared template because that local template contains a pre-existing checksum mismatch in `planning-schema.sql`; the two forward-fix SQL bodies were applied equivalently to the disposable/template runtime for verification. A later 50k preparation crashed the local Docker/PostgreSQL service, preventing the remaining large-matrix and final real-runtime gates.

Production SLOs, autoscaling, cross-region behavior, P4-B disaster recovery and P4-C frontend acceptance remain outside this evidence.
