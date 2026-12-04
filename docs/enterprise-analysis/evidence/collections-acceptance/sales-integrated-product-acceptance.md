# P5-SALES — Integrated product acceptance evidence

Date: 2026-12-04  
Status: **NOT COMPLETE**

## Final local scope closure — 2026-12-04

The final bounded local work is complete. The aggregate fact-budget correction, conservative 1k/5k/10k mixed-channel workloads, limit rejection, browser history/idempotency/cancellation/scope-isolation extension and documentation reconciliation were executed after the last backend change. The accepted exact Sales and Collections oracles remain preserved; the browser extension's disposable comparison fixture is recorded separately and is not substituted for them.

The release remains **NOT COMPLETE** because two Subledger baseline failures are external defects, historical FX and durable change tracking are explicitly deferred, Service multi-charge attribution is a separately governed dependency, and no production capacity certification is claimed. No frontend product code changed and no shared database or volume was reset.

## Current local acceptance-only follow-up — 2026-12-04

The recovered local stack supplied fresh evidence for the remaining executable Sales gates. PostgreSQL cursor/F49 tests passed **2/2** on disposable committed fixtures and the full Analysis PostgreSQL suite passed **37/37** on a disposable migrated clone. Real API + AnalysisWorker publication run `01a2407d-eee3-7b97-bd13-af50045bdfd7` completed with **2,200 EGP**, channels `AnonymousPos=500`, `NamedPos=700`, `UnknownLegacyOrigin=1,000`, **7 evidence**, **5 analyzer-generated recommendations**, **0 unresolved references**, and one persisted `Accepted` review.

The real-stack Playwright test `frontend/tests/e2e/sales-intelligence-real-stack.spec.ts` passed **1/1** without mocked auth or financial responses and verified explicit execution, exact API reconciliation, evidence linkage, review persistence, Arabic RTL desktop/mobile, English LTR desktop and no mobile horizontal overflow. Fresh screenshots were inspected from `artifacts/analysis-acceptance/sales-runtime-local-20261204-realstack/`. The retained Collections v3 oracle is unchanged: **622,815 / 30,550 / 592,265 EGP**, **39 evidence**, **35 recommendations**, **0 unresolved references**.

This does not close the release: no new high-cardinality performance certification was produced after the low-disk recovery attempt, two external Subledger regressions remain, and 17 F01–F50 rows remain owner-deferred. No frontend product code changed, no shared volume/business database was deleted, and production exposure remains prohibited.

## Supported development contract

The Sales Intelligence frontend uses the existing `/api/v1/analysis` surface and sends `code=sales-intelligence` for history. New runs use `DocumentDate`; persisted historical versions are rendered from their returned definition/date basis. The client uses the definition-scoped Sales permissions, exact Backend review decisions (`Accepted`, `Rejected`, `Deferred`), canonical `evidenceReferences`, explicit completeness states, separate currencies and nullable-safe fields. Historical labels do not call live Directory data.

## Fresh local gates

| Check | Result |
|---|---|
| `pnpm run typecheck` | PASS |
| `pnpm run test:frontend` | 319/319 PASS |
| `pnpm run architecture:frontend` | PASS |
| `pnpm run localization:verify` | PASS |
| `pnpm run api:drift` | PASS — 64 API paths |
| `pnpm --dir frontend build` | PASS |
| `dotnet build backend/Backend.sln --configuration Release --no-restore` | PASS — 0 warnings, 0 errors |
| `CommercialSalesAnalyzerTests` | 15/15 PASS |
| `CollectionsHygieneAnalyzerTests` | 7/7 PASS |
| `ArchitectureTests` | 23/23 PASS |

## Financial and runtime evidence retained

- Sales oracle (`01a23e5c-cc50-73a8-905c-5471ebc34333`): 2,200 EGP, six evidence rows, zero unresolved recommendation evidence references.
- Collections v3 Development Seed oracle (`01a23e5d-1ae8-7fe6-9db0-8362791502c8`): gross open/due/overdue debit 622,815 EGP; open credit 30,550 EGP; signed net open/due 592,265 EGP; exactly 39 evidence rows; exactly 35 recommendations; zero unresolved references.
- These runtime identifiers are prior accepted evidence and were not relabeled as fresh after the current frontend/history source change.

## Blocked gates

Docker Desktop processes exist, but `com.docker.service` is `Stopped`; Docker Engine `/version` and `/containers/json` return HTTP 500. The 127.0.0.1:15432 listener is owned by `com.docker.backend` and is not accepted as a proven PostgreSQL session. No shared volume was deleted, no business data was reset, credentials were not bypassed, and RLS was not weakened.

The full Analysis test project reported 22 passing tests and 14 environment-gated failures because the disposable runtime/admin connection variables were not available. Real-stack frontend Playwright, fresh API/worker publication, current history cursor isolation, permission revocation after the backend correction, mobile RTL/English inspection, and persisted review proof are therefore **NOT RUN**, not waived. Mocked browser fixtures may support contract development but do not satisfy this gate.

Remaining blockers are the environment recovery, two unchanged external Subledger latency failures, the unaccepted calibrated 100k local repetition, and owner decisions in the decision register. Production exposure and `MODULE COMPLETE` remain prohibited.

## P6 authoritative integrated acceptance — 2026-12-05

The preceding sections are historical recovery notes. The current candidate was verified after the final source-lineage change and the earlier browser/API/worker changes. The separate real-browser scenarios are now deterministic: the populated scenario requires recommendations, opens and accepts one recommendation with persisted evidence; the empty/suppressed scenario uses a future period and requires the genuine Arabic empty/suppressed state. The final Playwright result is **2/2 passed**, with no conditional recommendation-review skip.

Fresh inspected screenshots are retained under `artifacts/analysis-acceptance/sales-runtime-local-20261204-realstack/`: `sales-real-initial-ar.png`, `sales-real-completed-ar.png`, `sales-real-mobile-ar.png`, `sales-real-desktop-en.png`, and `sales-real-empty-ar.png`. They show the Oxford Navy shell, crisp white bordered cards, Arabic RTL and English LTR, the populated reviewed state, the genuine empty/suppressed state, and a 390px mobile layout without horizontal overflow.

The current backend evidence is: Analysis **45/45**; Invoicing **19/19**; Subledger **42/42**; Service cross-module acceptance **1/1**; Security **7/7**; Architecture **23/23**; Debug and Release solution builds **0 warnings / 0 errors**; frontend typecheck, architecture/localization, 319 frontend tests, API drift (64 paths), migration policy (319 SQL files), release gates (73 controls), and frontend production build all pass. The final Sales performance matrix is recorded in [sales-performance-matrix.md](sales-performance-matrix.md), including repeated 1k/10k/50k measurements, the 100k final measurement, concurrent cancellation, resource impact, and zero unresolved references.

The migration-forward verification applied **316 ordered platform scripts**, including the direct-source constraint fix, and verified `direct` is accepted while null legacy source remains `UnknownLegacyOrigin`. No production deployment was performed.

The only remaining external dependencies are locked contract decisions, not missing engineering fixtures: (1) trusted creation-provenance persistence for legacy null-source direct invoices (F02), (2) Finance-approved historical FX snapshot/rate-purpose semantics (F14), (3) a durable monotonic source-change marker/denominator approved by Invoicing, (4) approved charge tax-treatment exposure at the Analysis source boundary, and (5) Service's stable multi-charge identity/workflow. The implementation fails closed and records each boundary; it does not invent financial truth. This evidence therefore supports release readiness only up to those precise external decisions and does not authorize production deployment or `MODULE COMPLETE`.
