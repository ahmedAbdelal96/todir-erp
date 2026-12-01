# Backend truth and reliability closure — 2026-12-02

## Scope and authority

This record covers the backend-owned Collections Hygiene closure against the canonical Subledger and Analysis contracts. It does not approve the product UX, financial interpretation, or the full Collections module. The Subledger Module Pack remains authoritative for open-item ownership, polarity, due-date semantics, settlement history, and the boundary between receivable exposure and cash.

## Runtime truth reproduced

On disposable PostgreSQL database `todir_backend_postmove_verify_20261202`, the canonical DbMigrator and Development Seed completed with 311 ordered scripts from 29 manifests. The separate API and AnalysisWorker were started against that database after the final backend source move and build.

Run `01a23404-b2d9-7a80-bf3e-5efcf98e59ad` produced the same persisted state through the worker and HTTP API:

| Fact | Persisted / HTTP result |
|---|---|
| Run and job status | `Completed` / `Completed` |
| Result version | `3` |
| Evidence rows | `39` |
| Recommendation rows | `35` |
| Gross open debit | `EGP 622,815`, 35 items |
| Gross due debit | `EGP 622,815`, 35 items |
| Gross overdue debit | `EGP 622,815`, 35 items |
| Open credit balance | `EGP 30,550`, 4 items |
| Signed net open position | `EGP 592,265`, 39 items |
| Recommendation evidence | `35/35` have one or more persisted evidence IDs; zero empty evidence arrays |
| First evidence | `INV-DEV-1001`, `EGP 100,000` |
| HTTP resources | run, result, evidence and recommendations returned `200` |
| Worker readiness | `/health/ready` returned `200` after verifying the database and Analysis tables |

This proves that the prior “queued history / no recommendations” observation was not a backend calculation or persistence failure. It is a frontend state/retrieval presentation defect to be handled by the frontend owner: refresh the selected run after completion, preserve legal-entity scope, and distinguish an unavailable/error response from a valid empty collection.

## Backend corrections

- `analysis.run.read_own` now authorizes only the requesting actor's run status. It cannot be used by another user to read that run; history access remains the explicit broader status permission.
- Result, evidence, and recommendation reads now return no resource before a run is completed instead of presenting a queued/failed run as an empty result collection.
- Publication is fail-closed: result definition/run identity must match, recommendation IDs must be unique, every recommendation must declare evidence, and every evidence reference must resolve to a persisted stable source identity or an unambiguous legacy reference. The transaction publishes neither result nor recommendations when these checks fail.
- Evidence sampling is hard-bounded at 500 rows while retaining every recommendation source identity.
- An extraction page sequence must end with `Complete=true`; an incomplete source cannot publish a green result.
- Queued cancellation is durable and immediately marks the run/job cancelled. Running cancellation remains cooperative and fenced. The existing claim function's cancellation guard is retained through the canonical forward-fix chain.
- AnalysisWorker releases the concurrency permit when claiming fails and drains tracked in-flight jobs during graceful shutdown. Readiness performs a real connection/schema check for `platform.tenant`, `business_analysis.analysis_definition`, and `business_analysis.analysis_job`.

## Verification

- Analysis focused tests: `6/6` passed.
- PostgreSQL Analysis integration tests on the disposable seeded database: `7/7` passed, including queued/running cancellation, lease fencing, retry budget, concurrent claiming, permanent failure, and fail-closed recommendation evidence publication.
- Release builds passed with zero warnings/errors for Analysis, AnalysisWorker, and API.
- Real HTTP run through API + AnalysisWorker completed and returned the persisted metrics/evidence/recommendations above.

## Remaining handoff

Frontend must correct the stale/error/empty rendering and completion refresh behavior without changing backend financial truth. Finance/domain owner approval remains required for signed display semantics and the cash-metric deferral. Historical knowledge-time reconstruction, branch-capable source reads, and cash KPIs remain explicitly deferred.
