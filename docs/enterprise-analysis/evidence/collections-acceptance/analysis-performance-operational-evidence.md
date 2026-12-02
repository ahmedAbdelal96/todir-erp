# Analysis performance and operational evidence

Date: 2026-12-02  
Source baseline: `fb59267814bc67c5b7fe48048d81455d37afb081`  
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
- a deterministic, lazy-prepared disposable benchmark matrix so only one large clone is live at a time;
- per-scenario source-fact, publication, unresolved-evidence, phase-timing and resource summaries;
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

The retained 1k, 10k and 20k A–E runs remain valid and completed with zero operational errors and completed analysis runs. The recovered environment then completed the full matrix with one disposable clone prepared and dropped per scenario:

| Source population | Operational result | Analysis result | Evidence/publication proof |
|---:|---|---|---|
| 1,039 (1k synthetic) | A–E completed; zero HTTP errors in the retained clean run | Completed | retained report under `artifacts/performance/analysis-mixed-load/p4-a-scale-1k/` |
| 10,039 (10k synthetic) | A–E completed; zero HTTP errors | Completed | retained report under `artifacts/performance/analysis-mixed-load/p4-a-scale-10k/` |
| 20,039 (20k synthetic) | matched A–E comparison; zero HTTP errors and zero sampled lock waits | Completed | query-plan and mixed-load evidence above |
| 50,039 (50k synthetic) | 5 × 120/120 operational requests; zero errors | C 1/1, D 4/4, E 1/1 completed | each published run had 500 evidence rows, zero unresolved references; source facts 50,039 |
| 100,000 total (99,961 synthetic) | 5 × 120/120 operational requests; zero errors | C 1/1, D 4/4, E 1/1 completed | each published run had 500 evidence rows, zero unresolved references; source facts exactly 100,000 |
| 100,040 total (100,001 synthetic) | 5 × 120/120 operational requests; zero errors | C 1/1, D 4/4, E 1/1 failed closed | every analysis failure was `analysis.dataset_limit_reached`; zero result/evidence/recommendation rows |

The 50k and 100k-total runs also exercised overlapping operational load, varying worker duration, four-worker concurrency in scenario D, expired-lease recovery in scenario E, idle capacity in A, and no sampled PostgreSQL lock waits. The harness records source facts, result/evidence/recommendation counts, unresolved evidence references, claim/extraction/calculation/publication timestamps, process resources, Docker samples, connections, active sessions, lock waits and maximum transaction age. These are local engineering budgets and observations, not production SLOs or capacity certification.

The existing analyzer safety boundary remains 100,000 source facts and was not raised. The >100k run proves fail-closed behavior and no partial publication.

The prior crash was recovered without volume reset. `todir-postgres-1` had exited with code `255`, `OOMKilled=false`, no restart policy and no PostgreSQL `PANIC`/OOM record. On restart PostgreSQL completed WAL recovery and became ready; the logs show a 916,727 kB end-of-recovery checkpoint with 9.381 s sync time. At the failure window the host had approximately 2.95 GB free on C: and 4.00 GB on D:, while the container had no explicit memory limit. The original harness held five large clones concurrently and generated repeated immediate checkpoints; the harness now prepares one named disposable clone per scenario and removes it immediately after collecting evidence. This reduces preparation I/O and disk pressure without changing the workload or business rules.

## Financial and reliability invariants

The existing Development Seed reconciliation remains the acceptance oracle: gross open/due/overdue debit `622,815 EGP`, open credit `30,550 EGP`, signed net open/due `592,265 EGP`, `39` evidence rows and `35` recommendations. No changed code touches those formulas. Analysis PostgreSQL integration passed `8/8`, including the new concurrent tenant-fairness regression; source-owner compatibility passed `1/1`. The existing deterministic recommendation/evidence regression remains `112` recommendations, `109` distinct mandatory identities, `500` bounded evidence rows and zero unresolved references.

## Commands and limitations

Executed: `dotnet run --configuration Release --no-restore --project backend/DbMigrator/DbMigrator.csproj -- --seed development` against fresh disposable `todir_p4ar_final_20261202` from `template0` (313 ordered scripts from 29 manifests; Development Seed Ready `2026-10-10`); real API and AnalysisWorker health `200`; real API run `01a2363a-f77b-7166-ad25-864e92f30df1`; Analysis unit tests `7/7`; PostgreSQL publication tests `8/8`; ArchitectureTests `23/23`; Subledger source compatibility `1/1`; matched A–E runs at 1k/10k/20k/50k/100k-total/>100k; and Release builds with zero warnings/errors. The shared historical template still records `planning-schema.sql` checksum `362540bd...` while the current repository hash is `41423B...`; DbMigrator correctly rejects that edited-applied baseline with “create a forward-fix migration instead.” No checksum or planning SQL was changed, and final acceptance used the fresh canonical database instead.

Production SLOs, autoscaling, cross-region behavior, P4-B disaster recovery and P4-C frontend acceptance remain outside this evidence.
