# P4-B security, reliability and production-readiness evidence

**Date:** 2026-12-02  
**Scope:** backend-only Analysis reliability and security gate; no frontend source or frontend tests changed.

## Delivered backend corrections

- Added a tenant-scoped, transaction-advisory-lock admission guard with a bounded pending-run setting. Idempotent retries return the authoritative persisted status; a different request fails closed with `analysis.admission_capacity` when the tenant cap is reached.
- Added configuration kill switches. Disabled submissions or workers return `analysis.processing_paused` (`503`), and worker readiness returns `503` while the worker is disabled.
- Revalidated Analysis module lifecycle and entitlement immediately before cancellation, review, and publication. A run cannot publish after the stored legal entity/module becomes unavailable.
- Added a safe persisted `failureCode` to run DTOs without exposing failure detail or stack traces.
- Registered the Ledger dependency in the dedicated AnalysisWorker host and added the direct project reference required by that composition root.
- Added a forward-only database hardening script that removes PUBLIC execution of Analysis job claim/lease functions while retaining the `erp_app` grants.
- Restored `planning-schema.sql` to its historical applied checksum. The existing `planning-forward-fix-acceptance-idempotency.sql` remains the sole forward change for the three planning idempotency columns.

## Independent reproduction and correction

The deterministic skew fixture contained 603 high-value overdue items, three overlapping rule matches, and nine smaller eligible partially settled items. Actual recommendations were selected by the existing rule-local limits: 100 overdue and 12 partial-settlement recommendations. The corrected publication path reserves the canonical stable identities of all selected recommendations, deduplicates the reservation set, then fills the remaining evidence budget with the existing sampling order. The result was 109 distinct mandatory identities and 500 unique evidence rows; repeated selection was deterministic and every persisted recommendation had an evidence row.

## Verification commands and results

| Gate | Result |
|---|---|
| Fresh template0 `DbMigrator --seed development` on `todir_p4b_final_fresh_20261202` | PASS — 314 ordered scripts from 29 manifests; Development Seed Ready `2026-10-10` |
| Existing-schema upgrade from `todir_analysis_reliability_20261128c` to `todir_p4b_upgrade_20261202` | PASS — old planning baseline was already applied, planning idempotency forward-fix applied, Analysis security hardening applied; no journal hash rewrite |
| `dotnet test backend/Tests/Modules/Analysis/AnalysisTests.csproj --configuration Release --no-restore` with real PostgreSQL | PASS — 17/17 |
| `dotnet test backend/Tests/Architecture/ArchitectureTests.csproj --configuration Release --no-restore` | PASS — 23/23 |
| `dotnet build backend/Backend.sln --configuration Release --no-restore -m:1` | PASS — 0 warnings, 0 errors |
| Analysis/worker/API focused Release builds | PASS — 0 warnings, 0 errors |
| Real PostgreSQL privilege assertions | PASS — PUBLIC cannot execute claim/renew; `erp_app` can claim; runtime cannot create objects in `business_analysis` |
| Real API + AnalysisWorker readiness on fresh final database | PASS — API `200`, worker `200` |
| Real API run on the upgraded disposable database | PASS — login, durable `202`, `Queued → Running → Completed`, persisted result/evidence/recommendations |
| Worker disabled readiness and submission pause | PASS — readiness `503`; submission `503 analysis.processing_paused` |

## Clean Development Seed reconciliation

The approved fixture and cutoff remain unchanged:

- Gross open/due/overdue debit: **622,815 EGP**
- Open credit: **30,550 EGP**
- Signed net open/due: **592,265 EGP**
- Evidence rows: **39**
- Recommendations: **35**

No financial formula, recommendation threshold, historical result, or public route was changed.

## Remaining limitations and explicit non-claims

- RabbitMQ was stopped in this local environment; API and worker logs recorded broker-unreachable retries. PostgreSQL-backed Analysis persistence/readiness was verified, but broker-connected integration and queue recovery were not re-certified in this run.
- This gate is not production-capacity certification, a full disaster-recovery restore certification, a customer-scale history benchmark, or a P4-C/P5 implementation.
- Finance/domain owner approval, historical/branch-capable source contracts, and cash KPI ownership remain deferred exactly as recorded in the existing acceptance documents.
