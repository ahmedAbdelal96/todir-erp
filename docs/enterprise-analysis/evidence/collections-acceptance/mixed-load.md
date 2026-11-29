# Collections Hygiene matched mixed-load evidence

**Status:** `PASS_WITH_LOCAL_LIMITS`  
**Verification date:** 2026-11-29  
**Harness:** `backend/Tests/Performance/analysis-mixed-load-benchmark.ps1`

## Method

The harness cloned the seeded disposable database `todir_analysis_reliability_20261128c` into disposable databases on the local PostgreSQL 18 Docker container `todir-postgres-1` (`127.0.0.1:15432`). Each scenario started a Release API and, where applicable, a separate Release `AnalysisWorker`. The workload called the read-only Subledger party-exposure operation while Analysis jobs ran independently.

Each scenario used 120 operational requests, operational concurrency 8, Analysis concurrency 4, and 20,000 synthetic open items added to the Atlas party. Warm-up and resource samplers were enabled. PostgreSQL connections, active sessions, lock waits and maximum transaction time were sampled, along with API/worker process CPU and memory and Docker PostgreSQL CPU/memory/I/O. Scenarios were:

| Scenario | Worker / Analysis activity | Recovery assertion |
|---|---|---|
| A | Worker disabled; read-only operational load | Operational path remains available |
| B | Worker enabled and idle; read-only operational load | Idle worker does not break operational path |
| C | One Analysis job plus operational load | One run reaches `Completed` |
| D | Four Analysis jobs plus operational load | Four runs reach `Completed` |
| E | One job reaches `Running`, worker is killed, operational load continues, worker restarts | Run reaches `Completed` after restart |

The first two matched runs were `20261129015418_24952_55dd8e2d` and `20261129141842_40484_37d6e3cc`. A corrected-label rerun `20261129150120_30876_287fb3e7` repeated all five scenarios with the same zero-error/recovery outcome. The raw JSON and sampler files are retained under the local ignored `artifacts/performance/analysis-mixed-load/` directory.

## Operational results

Latency values are milliseconds; each percentile row has 120 measured samples. `rps` is completed operational requests per second. Every scenario completed `120/120` requests with `0` errors in both matched runs.

| Scenario | Run 1 p50 / p95 / p99 | Run 1 rps | Run 2 p50 / p95 / p99 | Run 2 rps | Analysis result |
|---|---:|---:|---:|---:|---|
| A | 279.95 / 464.18 / 526.84 | 2.40 | 287.46 / 603.31 / 2178.98 | 1.86 | N/A |
| B | 428.40 / 714.69 / 2783.08 | 1.60 | 392.36 / 605.48 / 752.24 | 1.78 | N/A |
| C | 453.52 / 729.44 / 912.02 | 1.52 | 562.94 / 952.34 / 1098.74 | 1.25 | 1 `Completed` |
| D | 591.39 / 1020.82 / 1264.25 | 1.32 | 539.16 / 862.65 / 1280.75 | 1.29 | 4 `Completed` |
| E | 541.75 / 649.16 / 728.02 | 1.44 | 542.77 / 756.17 / 865.10 | 1.40 | 1 `Completed` after worker restart |

The corrected-label rerun measured A–E p50/p95/p99 as `406.09/801.20/987.95`, `538.54/859.56/1263.45`, `579.69/973.98/1111.99`, `710.35/1220.84/1576.91`, and `837.10/1243.94/1440.91` ms respectively, with `1.61`, `1.28`, `1.23`, `1.07` and `0.93` rps. It is recorded for evidence-label verification and was not substituted for the two-run repeatability comparison.

## Resource and database observations

Across the two matched runs, PostgreSQL sampled connections peaked at A/B/C/D/E: `5/7/6/10/14` in run 1 and `4/4/6/14/5` in run 2. Active sessions peaked at `2/1/1/1/1` and `1/1/1/2/1`. Lock waits were `0` in every scenario. Maximum transaction age remained below `0.010` seconds in both runs.

Run 1 Docker PostgreSQL peak CPU/memory was A/B/C/D/E: `152.51%/503.30MiB`, `108.88%/504.10MiB`, `196.99%/509.00MiB`, `415.50%/549.30MiB`, and `216.23%/525.30MiB`. Run 1 API peak working set was `282.88/270.61/311.16/310.97/307.29 MiB`; worker peak working set was `N/A/96.29/122.53/174.54/94.91 MiB` for A–E.

The second run showed the same zero-error and zero-lock-wait behavior, with normal local variance in latency and resource samples. P99 is statistically measured because the sample count is 120, but it is visibly noisier than p50/p95 (for example A varied from `526.84` to `2178.98` ms). It is therefore not a capacity limit or SLO claim.

## Broker and dataset limits

RabbitMQ was unavailable and the bus stopped during this matched local comparison; the separate RabbitMQ-connected smoke evidence remains PASS. PostgreSQL job state and the restart scenario remained authoritative. The data set is Development Seed plus 20,000 synthetic open items for one Atlas party, on a single local host. It does not represent customer distributions, multiple currencies, production concurrency, autoscaling, multi-region operation, or a production-sized broker topology. These results are P2 pilot evidence only; production-capacity certification is a later explicitly scoped performance mission.
