# UX, API and performance contract

## UX contract

The future page is a business route under the owning module, recommended shape `/subledger/analysis/collections-hygiene`; the exact registered destination must be reconciled with the current navigation registry during P2. Arabic-first RTL title: **تحليل تحصيلات العملاء**. Do not add a global Analysis sidebar item.

Journey: enter authorized route → choose definition/scope/date semantics/filters → review scope and warnings → press **بدء التحليل** once → observe queued/running status → open saved result → inspect evidence and bounded detail → review recommendation → optionally navigate to the owning workflow. Refresh, filter changes, route entry and browser back never create a second run. Duplicate submissions use idempotency and show the existing run.

List/history views use server pagination and stable cursors. Result sections show source freshness, cutoff, definition version, completeness, currency/UOM/date semantics and warnings. No technical identifiers, SQL errors or stack traces appear in Arabic UI. List and edit/create surfaces remain separate; recommendation review is a focused action surface, not an inline mutation in the result table.

Required future browser/component scenarios include: no auto-run; exactly one explicit run; duplicate-click idempotency; immutable old result after a new run; run-only user sees only own permitted history; unauthorized result/evidence denied; tenant switch clears stale data; mobile RTL overflow; loading/partial/failure/cancelled states; Arabic glossary and permission-aware route discovery.

## Proposed API contract (not implemented)

All routes use the existing `api/v1` convention and must be validated against current endpoint/error/authorization conventions before implementation.

| Method | Proposed route | Purpose | Required permission / side effect |
|---|---|---|---|
| GET | `/api/v1/analysis/definitions` | Catalog visible definitions and versions. | `analysis.catalog.read`; read only. |
| POST | `/api/v1/analysis/runs` | Validate filter snapshot and create one durable run/job. | `analysis.run.create`; idempotency key; no calculation in request. |
| GET | `/api/v1/analysis/runs/{runId}` | Own/history status and provenance summary. | own-read or history-read; read only. |
| POST | `/api/v1/analysis/runs/{runId}/cancel` | Request cooperative cancellation. | `analysis.run.cancel`; audit side effect. |
| GET | `/api/v1/analysis/runs/{runId}/result` | Published immutable result sections. | `analysis.result.read`; cursor for detail. |
| GET | `/api/v1/analysis/runs/{runId}/evidence` | Authorized evidence references/details. | `analysis.evidence.read`; scope recheck. |
| GET | `/api/v1/analysis/runs/{runId}/recommendations` | Recommendations and review state. | recommendation-read; read only. |
| POST | `/api/v1/analysis/recommendations/{id}/review` | Record review decision/note. | `analysis.recommendation.review`; optimistic version; no owner mutation. |
| POST | `/api/v1/analysis/recommendations/{id}/action-request` | Future separately authorized handoff. | Deferred; must revalidate owner workflow. |

DTOs include tenant/scope-safe identifiers, definition/version, filter hash, cutoff, status, timestamps, warnings, completeness, source provenance, cursor and `rowVersion`. Errors use existing problem-code conventions for invalid scope, forbidden, entitlement unavailable, stale version, duplicate idempotency, unsupported temporal semantics, source incomplete, cancelled, timeout and transient failure.

## Performance contract

P0’s local diagnostic/load archive is the baseline context, not a production SLO. P2 must measure API acknowledgement, source reads, computation, publication, result reads, errors, throughput, pool usage, locks, CPU, memory, I/O, worker concurrency, queue age, tenant fairness, cancellation and recovery. Use at least 30 warm repeated samples per scenario, controlled concurrency levels 1/4/16 (or the calibrated safe ceiling), and a separate repeat run; publish p50/p95/p99 only when the sample and error count make the percentile meaningful.

Initial proposed safety limits, subject to calibration and owner approval, are bounded source pages ≤500 facts, one active pilot job per tenant, separate Analysis pool, global worker concurrency 1, job timeout 15 minutes, and no measurable regression beyond the pre-run confidence interval for existing ERP smoke paths. These are proposed guardrails, not accepted production capacity limits. Development Seed cannot certify large-tenant capacity.

## P3 delivered contract notes

The current owning-module route exposes an explicit due-date cutoff, current-source warning, separate gross debit/open-credit/signed-position metric cards, visible party labels, evidence source references, recommendation amount/rule metadata and Accept/Reject/Defer review actions. Arabic and English resources remain parity-checked. Technical warning codes are mapped to business copy; they are not displayed as raw identifiers. P3 runtime evidence covers real API/Worker execution, one bounded RepeatableRead source snapshot across pages, and the hardened platform harness with diagnostic plus two controlled repetitions. The controlled platform dataset is Development Seed (`2` tenants, `4` legal entities, `300` parties, `142` open items) and is not a capacity claim.

## P4-A calibrated engineering notes

The worker continues to use a separate process and bounded global concurrency. PostgreSQL claim admission now prefers tenants with fewer active, unexpired leases and serializes only the short claim decision; execution remains concurrent. The owner source has a tenant/entity/due-date cursor index. These are engineering protections, not production SLOs or commercial entitlements.

Observed local guidance from the 1k/10k/20k matrix and matched 20k runs is: keep request acknowledgement separate from processing; treat `p95 ≤ 500 ms` for ordinary operational reads under the measured 8-concurrent local mix as a regression budget to investigate, not a customer promise; require zero HTTP errors and zero sampled lock waits; and require source extraction, calculation and publication phase timestamps for every performance run. The 50k/100k/beyond-boundary calibration remains open after local PostgreSQL service failure.

## P4-B backend contract notes

The additive `failureCode` run field is safe for clients and never carries failure detail. Retry responses preserve the authoritative stored `status` rather than assuming `Queued`. Operational failures use stable codes: `analysis.processing_paused` (`503`) and `analysis.admission_capacity` (`503`); idempotency hash conflicts remain `409`. Clients must treat readiness and pause responses as recoverable operational states, not as empty analysis results.

The API contract remains additive and no approved financial formula, threshold, historical result, evidence bound, or public route changed. Worker readiness, lifecycle revalidation, and database privilege evidence are recorded in [p4-b-security-reliability-evidence.md](evidence/collections-acceptance/p4-b-security-reliability-evidence.md).

## P5-SALES-04 Sales Intelligence v2 backend contract

The implemented Sales request uses `code`, `legalEntityId`, optional `branchId`, `fromDate`, `toDate`, optional `asOfDate`, bounded `pageSize`, and `dateBasis` (`PostingDate` or `DocumentDate`). The API request dates are inclusive; the result records normalized half-open current/comparison boundaries with equal duration. `PartyIds` is currently unsupported and is rejected explicitly rather than ignored.

The result payload is additive and currency-safe: `currencySummaries` are keyed by currency, `dimensions` use stable source identities without PII, `coverage` is preserved per source and Current/Previous period, and `completeness` is distinct from page completion. `sourceMetadata` reports source/session/freshness/isolation/read-only information and explicitly distinguishes a PostgreSQL transaction snapshot from a durable source-change watermark. The frontend must not calculate totals, date deltas, duplicate exclusion, source completeness or recommendation eligibility.

When the owner sources cannot prove an exact population boundary and durable marker, the backend returns `PartialWithWarnings` and suppresses recommendations. Evidence uses canonical `sourceType|sourceItemId` identities, reserves mandatory recommendation evidence before deterministic sampling, and never publishes more than 500 rows or an unresolved evidence reference. This contract is ready for owner approval and frontend handoff; it is not frontend acceptance, `MODULE COMPLETE` or a production-capacity promise.

## P4-B-F final backend integration notes

Exact idempotent retries are recoverable even while submissions are paused; a new request receives `503`, and a changed request using an existing idempotency key receives `409`. The API does not infer worker health from another process's configuration. Readiness is supplied by the running worker heartbeat and database check. Cursor misuse is a client error (`400`) and cannot broaden a result, evidence or recommendation page.

The fresh local Scenario C repeat (120 measured requests, concurrency 8) recorded p50 189.16 ms, p95 250.35 ms, p99 269.17 ms, 40.63 requests/second, zero HTTP errors, zero sampled lock waits, 20,427 source facts and one complete published result with 500 evidence rows and 85 recommendations. The local engineering budget remains p95 ≤500 ms, p99 ≤1000 ms and zero errors/lock waits; this is not a production SLO or capacity certification. Historical P99 observations (496.76/774.95/3304.93 ms) remain preserved as variance context.

## W.2 Permanent client simplicity and scope contract — 2026-12-05

The Sales Analysis client inherits the trusted legal entity and active branch. It renders no company selector when one entity is effective and no branch selector when one authorized branch is effective; a selector is shown only for a meaningful authorized choice. New runs expose `DocumentDate` only. Definition versions remain API/history metadata and are not user input. These rules reduce cognitive load without changing the backend `sales-intelligence` code or persisted historical contract.

The canonical user-facing labels are `تحليل المبيعات` / `Sales Analysis`, `عرض التحليل` / `View Analysis`, `التحليلات السابقة` / `Analysis History`, `توصيات لتحسين المبيعات` / `Recommendations for improving sales`, `تفاصيل الأرقام ومصادرها` / `Source information and reconciliation`, `البيانات مكتملة` / `Data is complete`, `الفترة الحالية` / `Current period`, and `الفترة السابقة` / `Previous period`. Generated, reviewed, accepted, rejected, deferred, suppressed, disabled, no-material, no-data, incomplete, and unavailable states are rendered separately from API truth.

The frontend may format and explain API-owned facts but must not derive financial totals, coverage, attribution, completeness, materiality, or recommendation eligibility. Populated recommendations and genuine empty/suppressed recommendations require separate deterministic real-stack browser scenarios; a conditional skip is not acceptance. Final product evidence must cover the real API, PostgreSQL and AnalysisWorker plus Arabic RTL, English LTR, and required responsive viewports.
