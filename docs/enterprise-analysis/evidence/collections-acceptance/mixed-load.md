# Collections Hygiene mixed-load evidence

**Status:** `PASS_WITH_LOCAL_LIMITS`  
**Verification date:** 2026-11-29  
**Harness:** `backend/Tests/Performance/analysis-mixed-load-benchmark.ps1`  
**Reduced durable dataset:** [mixed-load-results.json](mixed-load-results.json)

## Scope and corrected method

This evidence verifies the P2 Analysis/Collections Hygiene runtime under a controlled operational workload. It does not certify production capacity, customer-scale throughput, or a service-level objective.

Each accepted run cloned `todir_analysis_reliability_20261128c` into five disposable databases on PostgreSQL 18 (`todir-postgres-1`, `127.0.0.1:15432`). Each scenario used Release API output and, where applicable, a separate Release `AnalysisWorker`. The Development Seed was extended with `20,000` synthetic receivable open items for one active Atlas party. No shared development or customer database was touched.

The harness corrections were benchmark-only:

- replaced per-request/per-wave PowerShell `Start-Job` and `Invoke-WebRequest` generation with one reused `System.Net.Http.HttpClient` and a monotonic rolling async window;
- added a 24-request warm-up before every measured interval;
- randomized scenario order between repetitions (`c,a,e,b,d` and `d,b,a,e,c`) to expose order bias;
- used a valid active party, valid `dueDateAsc` open-item sort, a complete non-mutating application-preview payload, and matched debit/credit row versions;
- inserted synthetic data in `5,000`-row batches to avoid a single large transaction in the disposable test database;
- sampled the load-generator process itself, PostgreSQL connections/active sessions/lock waits/transaction age, API/worker memory and CPU, and Docker PostgreSQL CPU/memory/I/O;
- proved Analysis overlap using `analysis_run.started_at/completed_at` plus worker `ANALYSIS_PERF` phase markers.

The measured request mix was `192` party-exposure reads, `24` open-item reads, and `48` Subledger application previews per scenario. The preview is a safe transactional path: it performs validation/calculation and no financial write. Each measured scenario contained `240` requests at operational concurrency `8`; p50, p95 and p99 each have `240` valid samples. The harness still labels p99 as a local observation, not a capacity threshold.

## Scenario contract

| Scenario | Worker / Analysis activity | Required result |
|---|---|---|
| A | Worker disabled; mixed operational load | All operational requests succeed |
| B | Worker enabled and idle; mixed operational load | All operational requests succeed |
| C | One Analysis job overlaps the measured load | One run reaches `Completed`; overlap proven |
| D | Four Analysis jobs overlap the measured load | Four runs reach `Completed`; overlap proven |
| E | One job reaches `Running`, worker is terminated, load continues, worker restarts | Run reaches `Completed` after recovery; overlap proven |

## Accepted run results

Latency is milliseconds. Throughput is completed requests per second. Both runs completed `1,200/1,200` operational requests with zero errors.

| Scenario | Run 1 p50 / p95 / p99 | Run 1 RPS | Run 2 p50 / p95 / p99 | Run 2 RPS | Analysis / overlap |
|---|---:|---:|---:|---:|---|
| A | 236.93 / 369.24 / 523.28 | 31.98 | 227.22 / 331.36 / 428.81 | 34.51 | N/A |
| B | 318.34 / 591.19 / 662.90 | 23.03 | 206.55 / 358.60 / 401.97 | 36.26 | N/A |
| C | 315.40 / 523.22 / 581.99 | 24.20 | 391.40 / 630.96 / 795.20 | 19.56 | 1 `Completed` / proven |
| D | 487.75 / 779.15 / 833.52 | 15.66 | 211.98 / 327.16 / 595.66 | 35.92 | 4 `Completed` / proven |
| E | 365.81 / 610.25 / 655.58 | 20.26 | 292.85 / 475.10 / 510.25 | 26.51 | 1 `Completed` after restart / proven |

The second repetition changed the scenario order deliberately. Functional outcomes, zero-error behavior, Analysis completion and overlap proof repeated. Latency moved with order and shared Docker resource contention; therefore the table is evidence of behavior under this local configuration, not a production SLO or a claim that Analysis has a fixed percentage overhead.

## Runtime and resource observations

The durable reduced dataset contains the full per-scenario resource observations. The key bounds were:

- PostgreSQL sampled connections: `17–29` in run 1 and `17–23` in run 2; active sessions were `1–2` and lock waits were `0` in every scenario.
- Maximum sampled transaction age stayed below `0.018` seconds.
- API peak working set was `252.86–320.39 MiB` in run 1 and `290.37–315.93 MiB` in run 2.
- Worker peak working set was `94.69–185.03 MiB`; worker-recovery peak was `126.80 MiB` in run 1 and `124.90 MiB` in run 2.
- Load-generator peak working set was `108.09–132.44 MiB` in run 1 and `135.83–153.10 MiB` in run 2. It ran in one process and used no request `Start-Job` workers.
- Docker PostgreSQL peak CPU reached `593.26%` in run 1 and `460.87%` in run 2; final sampled memory remained `476.3–537.5 MiB` and `511.4–551.7 MiB` respectively. The host is shared, so CPU is a contention signal, not a product limit.
- Analysis phase durations were approximately `6.3s` for C, `6.8–8.1s` per D job, and `33.0–34.8s` for E including worker recovery. All statuses were `Completed`.

## Historical comparison and interpretation

The earlier P2 harness results remain historically retained below and in repository history; they are not used as the corrected acceptance result. That harness used a fixed scenario order, `Start-Job` request generation, `120` requests, one read-only exposure endpoint, and no explicit measured overlap. Its apparent A-versus-active-scenario differences could not separate load-generator overhead, endpoint mix, scenario order, and actual Analysis contention.

Archived pre-correction observations (milliseconds; p50 / p95 / p99; two original repetitions) were:

| Scenario | Original run 1 | Original run 2 | Corrected-label rerun |
|---|---:|---:|---:|
| A | 279.95 / 464.18 / 526.84 | 287.46 / 603.31 / 2178.98 | 406.09 / 801.20 / 987.95 |
| B | 428.40 / 714.69 / 2783.08 | 392.36 / 605.48 / 752.24 | 538.54 / 859.56 / 1263.45 |
| C | 453.52 / 729.44 / 912.02 | 562.94 / 952.34 / 1098.74 | 579.69 / 973.98 / 1111.99 |
| D | 591.39 / 1020.82 / 1264.25 | 539.16 / 862.65 / 1280.75 | 710.35 / 1220.84 / 1576.91 |
| E | 541.75 / 649.16 / 728.02 | 542.77 / 756.17 / 865.10 | 837.10 / 1243.94 / 1440.91 |

The corresponding historical run identifiers were `20261129015418_24952_55dd8e2d`, `20261129141842_40484_37d6e3cc`, and the corrected-label rerun `20261129150120_30876_287fb3e7`.

The corrected harness removes those confounders and adds explicit overlap/resource proof. The accepted repetitions show no request errors, no lock waits, successful worker recovery and no consistent latency regression direction across reordered runs. The remaining variance is attributable to the shared local Docker/PostgreSQL host and scenario order; it is documented rather than hidden.

## Dataset and operational limits

- The dataset is Development Seed plus `20,000` synthetic open items for one active party, one tenant/legal entity and EGP. It does not model customer distributions, multiple currencies, many tenants, production concurrency, broker contention, autoscaling, multi-region operation, or production hardware.
- RabbitMQ was unavailable during the matched local comparison; PostgreSQL remained the durable job source and the separate RabbitMQ-connected smoke evidence remains valid.
- The two pre-existing Subledger performance-fixture failures remain external (`AgingLatencySeparatesCurrentHistoricalAndNormalPartyWork` and `AutoApplySuggestionLatencyStaysBoundedForLargeParties`). No Subledger or Analysis business logic was changed to force this evidence green.
- Production-capacity certification remains deferred to a separately authorized performance mission.

## Reproduction commands

```powershell
pwsh -NoProfile -File backend/Tests/Performance/analysis-mixed-load-benchmark.ps1 `
  -OperationalRequests 240 -WarmupRequests 24 -OperationalConcurrency 8 `
  -AnalysisConcurrency 4 -SyntheticOpenItems 20000 `
  -ScenarioOrder c,a,e,b,d -ApiPortBase 7391

pwsh -NoProfile -File backend/Tests/Performance/analysis-mixed-load-benchmark.ps1 `
  -OperationalRequests 240 -WarmupRequests 24 -OperationalConcurrency 8 `
  -AnalysisConcurrency 4 -SyntheticOpenItems 20000 `
  -ScenarioOrder d,b,a,e,c -ApiPortBase 7491
```

Raw run directories remain local under `artifacts/performance/analysis-mixed-load/`; the reduced committed dataset is the independently reviewable evidence record.

## P3 rerun continuation — 2026-11-29

The P3 controlled repetitions are summarized in [collections-business-acceptance.md](collections-business-acceptance.md) and [collections-business-acceptance.json](collections-business-acceptance.json). The historical P2 measurements in this document remain unchanged; the P3 record is the current engineering verification and is labelled local pilot evidence rather than production capacity certification.
