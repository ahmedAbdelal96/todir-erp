# EA-P4-C Frontend Integration & Resilience Acceptance Evidence

**Date:** 2026-12-02  
**Scope:** FRONTEND AGENT ONLY (`P4-C`) against reviewed backend baseline `a15646a59145cebbbeac6c8686877ff787cb371f` and fresh canonical disposable PostgreSQL database `todir_ea_p4c_final_20261202` (314 ordered scripts from 29 manifests, Development Seed `2026-10-10`).  
**Non-claims:** Does not claim Finance Owner approval, Product Owner acceptance, full P4 completion, production-capacity certification, or `MODULE COMPLETE`.

## 1. User-Journey & Friction Assessment

Inspected journeys across business owner, finance manager, collections employee, returning user, Arabic mobile user (390px), restricted user (`sales@atlas.com`), and users encountering slow acknowledgement, network interruption, paused service, capacity limits, invalid cursors, or concurrent edits:

- **First-use clarity:** Enhanced `!selectedRunId` state to explain decision purpose, legal-entity scope, cutoff date semantics, current-balances-only limitation, and advisory-only boundary without requiring documentation.
- **Uncertain-response recovery:** Previously `pendingRunIdempotencyRef` lived only in React `useRef` and was lost on reload/navigation. Now persisted in `sessionStorage` scoped to `actorId|membershipId|tenantId|legalEntityId|dueBefore`, preserving the exact `idempotencyKey` across reloads and across `503 analysis.processing_paused` during recovery.
- **Distinct P4 operational error & `failureCode` mapping:** `AnalysisRun.failureCode` and backend problem codes (`analysis.processing_paused`, `analysis.admission_capacity`, `analysis.idempotency_conflict`, `analysis.cursor_invalid`, `analysis.dataset_limit_reached`, `analysis.module_unavailable`) now map to localized Arabic/English business guidance and supported recovery actions instead of collapsing into generic network errors.
- **Cooperative cancellation & race handling:** Distinguishes `CancellationRequested` pending state, confirmed `Cancelled`, completion winning the race (`cancelRaceCompletedTitle`), and unauthorized/unavailable cancellation errors.
- **Legacy evidence & cross-page deduplication:** Legacy fallback matching without `evidenceReferences` now fails closed unless the complete bounded population has been examined and is unambiguous; history and evidence lists deduplicate by stable ID across pages.
- **409 conflict note retention:** `CollectionsRecommendationReviewDialog` retains user-entered notes in read-only mode after a `409` conflict even when the concurrent reviewer moved the recommendation out of `Open`.

## 2. Traceable 25-Scenario Acceptance Matrix

| # | Scenario | Classification | Verification Proof | Result |
|---|---|---|---|---|
| 1 | First visit does not create a run | Real Backend | `analysis-p4c-acceptance.spec.ts` (`REAL-1`, `runPosts === 0`) | PASS |
| 2 | Explicit submission creates one durable run | Real Backend | `REAL-1` (`runPosts === 1`, `X-Idempotency-Key` present) | PASS |
| 3 | Uncertain response recovered with same key | Simulated Fault | `SIMULATED-3` (`route.abort("failed")` -> reload -> same `X-Idempotency-Key`) | PASS |
| 4 | Existing-run status (`existing: true`) interpreted | Simulated Fault | `SIMULATED-3` (`202` with `existing: true, status: "Completed"`) | PASS |
| 5 | Leave and reopen saved result without new POST | Real Backend | `REAL-1` (`runPosts` unchanged on reopen) | PASS |
| 6 | All 6 financial values, currencies, and counts match UI | Real Backend | `REAL-1` (individual labels, `622,815.00 EGP`, `30,550.00 EGP`, `592,265.00 EGP`, `35`/`4`/`39` counts) | PASS |
| 7 | Saved values remain unchanged after newer run | Real Backend | `REAL-1` (newer `2026-12-04` run created, then `?runId=${createdRunId}` reopened with immutable values) | PASS |
| 8 | Exact linked evidence retrieved from later page | Simulated Multi-Page + Real Drawer | `analysis-real-stack.spec.ts` (`INV-USD-PAGE2`) + `REAL-1` (`sourceType\|sourceItemId` verified) | PASS |
| 9 | Legacy duplicate references fail closed | Unit / Slice Test | `subledger-slice.test.ts` (`legacyIncomplete`, `legacyAmbiguous`, cross-page `fetchBoundedLinkedEvidence`, repeated cursor, 500-row cap) | PASS |
| 10 | Real queued/running cancellation | Real Backend + Simulated | `REAL-2` (real worker finishes 71-item seed in <1s; deterministic `Queued`/`Cancelled` proved in `SIMULATED-5` via `page.route`) | SIMULATED FOR DETERMINISTIC WINDOW |
| 11 | Real running cancellation / cancel-race | Simulated (`page.route`) + Code | `SIMULATED-5` (`CancellationRequested` -> `Cancelled`) + `cancellationPendingRunId` / `cancelRaceCompletedNotice` | PASS (SIMULATED) |
| 12 | Real/simulated failed-run recovery (`dataset_limit_reached`) | Simulated Fault + Unit | `SIMULATED-3` (`failureCode: "analysis.dataset_limit_reached"`) + `subledger-slice.test.ts` | PASS |
| 13 | Processing pause with authorized saved history available | Simulated Fault | `SIMULATED-3` (`503 analysis.processing_paused` preserves uncertain key & history) | PASS |
| 14 | Admission-capacity handling (`503 analysis.admission_capacity`) | Simulated Fault | `SIMULATED-3` (`الخدمة مشغولة حالياً`) | PASS |
| 15 | Unsupported dataset handling (`analysis.dataset_limit_reached`) | Simulated Fault | `SIMULATED-3` (business copy without exposing `100,000` raw threshold) | PASS |
| 16 | Genuine empty result (`SECONDARY` entity) | Real Backend | `REAL-2` (`d8eb39bb-b048-7c5d-bacd-e3a923eee21c`) | PASS |
| 17 | Retrieval failure does not appear as empty data | Simulated Fault | `analysis-real-stack.spec.ts` (`500` on `/recommendations`) | PASS |
| 18 | Resource-level restricted user (`403`) | Real Backend (`sales@atlas.com`) + Simulated (`page.route` `/result` `403`) | `REAL-2` (`sales@atlas.com`) + `SIMULATED-5` (`200 Completed` status with intercepted `403` on `/result`) | REAL (ROUTE/ROLE) + SIMULATED (RESOURCE-ONLY) |
| 19 | Permission or scope change while request is delayed | Simulated + Unit | `SIMULATED-5` (delayed `POST /runs` + entity switch) + `activeScopeRef` (`actorId`, `membershipId`, `tenantId`, `legalEntityId`, `permKey`, `selectedRunId`, `reviewTargetId`) | PASS |
| 20 | Review conflict recovery (`409`) retaining note | Real Backend | `REAL-1` (concurrent API `204` -> UI `409` -> note preserved) | PASS |
| 21 | Accept, Defer, Reject persistence | Real Backend | `REAL-1` (`Accept` + mobile `Defer`) + `analysis-real-stack.spec.ts` | PASS |
| 22 | Stable identity-based customer counts | Unit + Real Backend | `summarizeRecommendationCustomers` + `REAL-1` (`35` recs / `31` customers) | PASS |
| 23 | Arabic RTL and English LTR complete journeys | Real Backend + Simulated | `REAL-1` (AR RTL) + `SIMULATED-4` (EN LTR) | PASS |
| 24 | Actual 390px mobile interactive review | Real Backend | `REAL-1` (390x844 RTL: zero overflow, evidence drawer, `Defer` submitted) | PASS |
| 25 | Large-history pagination without duplicate visible rows & `cursor_invalid` recovery | Simulated Fault | `SIMULATED-4` (`run-h-6` deduplicated across pages, `400 analysis.cursor_invalid` -> reload from start) | PASS |

## 3. Observed Performance (Local Disposable Stack)

Captured from `artifacts/analysis-acceptance/p4-c/perf-observations.json` against `todir_ea_p4c_final_20261202` (Development Seed):
- `routeToUsableContentMs`: `2197 ms`
- `clickToAckMs`: `98 ms`
- `clickToCompletedResultMs`: `2940 ms`
- `savedResultReopenMs`: `1651 ms`
- `evidenceDrawerLoadMs`: `152 ms`

Environment limits: local single-node Docker PostgreSQL 18.6 + Vite dev server + Debug `Api.dll`/`AnalysisWorker.dll`; not a production-capacity certification.

## 4. Visual Self-Review

`FINAL VISUAL SELF-REVIEW: PASS`  
Inspected screenshots in `artifacts/analysis-acceptance/p4-c/`:
- `p4c-01-first-use-ar.png` (Arabic RTL desktop first-use)
- `p4c-02-completed-ar.png` (Arabic RTL desktop completed 6-metric workspace)
- `p4c-03-linked-evidence.png` (Linked evidence QuickPeekDrawer)
- `p4c-04-mobile-390-review.png` (390px mobile RTL interactive review)
- `p4c-05-uncertain-recovery.png` (Uncertain submission recovery banner)
- `p4c-06-paused-with-history.png` (Paused service preserving uncertain request)
- `p4c-07-dataset-limit-failed.png` (Dataset limit failed state with accessible history)
- `p4c-08-english-ltr-history.png` (English LTR history pagination)

## 5. Shared Frontend Backlog (`AppShell` — Outside Analysis Ownership)

Independently observed during visual inspection and recorded for a separate shared-frontend mission (no `frontend/app/` redesign performed in this mission):
1. Desktop header clipping at `1280×720`.
2. Tenant/user identity wrapping in the topbar.
3. Language-switch control wrapping.
4. Excessive mobile header height at `390×844`.
