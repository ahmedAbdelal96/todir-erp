# Inventory Intelligence — final local correction acceptance

Date: 2026-12-15 (Africa/Cairo). Assignment baseline: `d7987602c62b53b1feea932b88aa80c480ed2231`. Tested source and evidence tree: `acedf437a8a0ef0e501b54042522e3c76bb2999a`.

**Disposition: READY FOR EXPLICIT PRODUCT OWNER REVIEW** for the bounded Inventory Intelligence correction scope. The corrections and listed local gates passed. This is not human approval, production certification, or `MODULE COMPLETE`.

## Scope and governance

The canonical [Inventory Intelligence specification](../../INVENTORY_INTELLIGENCE_SPECIFICATION.md), root/backend/frontend manuals, Product Engineering Principles, and the ERP backend, frontend, and analysis architect skills governed this combined correction. The applicable Inventory, Analysis, Sales, Manufacturing, Ledger, Catalog, and Purchasing owner contracts remained in scope. The product remains saved-result-first and review-only. It does not purchase, transfer, issue, or adjust stock automatically.

The original baseline is preserved. Corrected movement and demand semantics increment the Analysis definition/policy version to 2. Historical results are not rewritten. Financial and business facts remain owner-sourced, scoped, and explicit when unavailable.

## Independent review disposition

| Finding | Correction and independent proof | Disposition |
|---|---|---|
| Historical movement disappeared with zero current balance | Activity aggregation is read independently from current stock positions. A fresh migrated-PostgreSQL fixture receives 100 units into Lot A, receives 50 into Lot B, and issues Lot A completely. The owner-source oracle asserts Lot A has no current position, Lot B remains at 50, and product-period gross issues and net consumption are each exactly 100 with one issue movement. `DepletedLotActivityRemainsVisibleAndReturnsAndReversalsReduceNetConsumption` additionally asserts the analyzer preserves 100 observed issues and emits no false nonmoving-capital recommendation while stock remains 50; returns/reversals are separately checked. | PASS |
| Demand horizons and reservation lineage | `FutureConfirmedDemandOutsideActivityPeriodStillUsesCurrentFreeStock` verifies free stock 20 against confirmed demand 100 produces exactly 80 uncovered. Reservation tests prove linked demand is deducted once, conflicting reservations suppress the decision, and Manufacturing demand is retained. Undated demand stays undated. | PASS |
| Redistribution and purchase decisions | Source stock is protected for Sales and Manufacturing requirements. `RedistributionIsBoundedByDestinationNeedAndSourceSurplusAfterProtectingSourceDemand` and `RedistributionProtectsUnassignedManufacturingRequirementsAndSuppressesUnprovenSourceSurplus` verify bounded movement candidates and suppression when surplus is not proven. Purchase review does not invent an arrival date. | PASS |
| Financial and source authorization | Owner Inventory cost/valuation authorization is required in addition to Analysis value access. Current access is checked through run, extraction, result, evidence, recommendation, review, and history boundaries. Real browser revocation removed cached unauthorized data and denied result/evidence/recommendation/review reads; foreign-entity access was denied. Financially restricted screenshots contain no inventory carrying values. | PASS for the exercised real-stack scopes and revocations |
| Valued Sales returns | Real valued stock began at quantity 1 and 4 EGP carrying value, was issued, then returned as 0.4 and 0.6. Independent SQL expected 1.6 and 2.4 EGP return value, 4 EGP total, two posted accounting facts, two posted journals, and equal debit/credit totals of 4 EGP. Persisted stock and cost state returned to quantity 1/value 4 EGP. Exact replay created no extra operation; changed replay returned 409. | PASS |
| Saved-result-first behavior | The real UI shows the latest authorized compatible saved result with its original stock snapshot and activity period. Filter edits, route visits, and reload do not submit a run. A prior result stays visible during a refresh and after cancellation or failed source-lifecycle publication. | PASS |
| Prioritization and usability | Candidate sorting occurs before the 100-item output bound. `HighPriorityShortageSurvivesTheRecommendationOutputLimit` proves a high-priority shortage survives 101 lower-priority candidates and the result reports omitted recommendations. Owner navigation and evidence actions are visible in the real populated workspace. | PASS |
| Bounded reads and extraction | Inventory movement, negative-stock, reservation, demand, and supply populations are separately paged and bounded by the configured total fact limit. Owner reads use repeatable-read snapshots; missing cursors, incomplete populations, and invalid boundaries fail closed. A focused migrated-PostgreSQL measurement captured 7 source-read commands, one balance page, one activity page, one activity aggregate command, and one activity-population count command. `EXPLAIN ANALYZE BUFFERS` over the two seeded movement rows used `stock_movement_history_idx`, returned one aggregate row, and reported 0.340 ms execution, 6.875 ms planning, 8 shared-hit execution buffers, and 487 shared-hit planning buffers. This is a small Development Seed measurement, not a multi-page or capacity benchmark. | PASS for bounded correctness and the measured seeded read path. No million-scale capacity claim is made. |
| Live product evidence | Ten final screenshots were captured from the real migrated PostgreSQL, API, AnalysisWorker, Vite, and Chromium run, then visually inspected for direction, layout, disclosure, persisted result state, and the active/failed refresh states. | PASS |

## Local verification

| Gate | Final result |
|---|---|
| Analysis suite, migrated PostgreSQL | **73/73 PASS**, zero skipped. The suite includes the PostgreSQL integration cases. |
| Inventory suite, migrated PostgreSQL | **47/47 PASS**, zero skipped |
| Exact depleted-lot owner-source oracle | **1/1 PASS** in a separate fresh migrated PostgreSQL Development Seed database. `InventoryIntelligenceIncludesDepletedLotIssuesAlongsideRemainingLotBalance` independently verifies Lot A 100/0 after full issue, Lot B 50 on hand, and product activity exactly 100. See [test log](logs/inventory-depleted-lot-oracle.log). |
| Focused Inventory read measurement | **1/1 PASS** on a separate migrated Development Seed database; [captured command counts and query plan](logs/inventory-read-measurement.log) |
| Sales suite, migrated PostgreSQL | **2/2 PASS**, zero skipped |
| Ledger suite | **59/60 PASS** in the grouped campaign; the single worker-recovery test initially lacked a broker because that campaign had RabbitMQ disabled. The exact worker-recovery test then passed **1/1** on a separate seeded disposable database with local RabbitMQ. No Ledger source change was made to address this harness configuration. |
| Real browser/API/Worker/PostgreSQL | **2/2 Playwright PASS** on the final source tree |
| API Release build | **PASS**, 0 warnings, 0 errors |
| AnalysisWorker Release build | **PASS**, 0 warnings, 0 errors |
| Frontend typecheck, architecture/localization, broader unit suite | Previously passed on the unchanged frontend production sources: typecheck PASS, architecture/localization PASS, frontend 334/334. The current real browser exercised the final frontend source. |

The grouped real-stack campaign used the existing disposable PostgreSQL runner, 346 ordered migration scripts, canonical Development Seed, distinct runtime/admin connections, API on `127.0.0.1:5080`, Vite on `127.0.0.1:5173`, and AnalysisWorker on `127.0.0.1:5092`. Test IDs were `invintel-review-20261215` and the focused Ledger retest `invintel-ledger-broker-retest-20261215b`. The read measurement used `invintel-read-measurement-20261215`. All disposable PostgreSQL runs completed and cleaned their runner-owned resources. The temporary RabbitMQ broker was also removed. An unrelated pre-existing container was preserved.

The first browser attempt failed at session startup and its second page navigation saw Vite unavailable. API logs showed successful session-context responses. A subsequent instrumented run completed both browser cases, with session payload structure validated and no product failure. The initial Ledger failure was the deliberate empty broker setting in the grouped runner; it was not hidden, and the exact failing test was rerun successfully with a live local broker.

Logs are retained under [logs](logs/). The real browser run IDs are recorded in `playwright.log` and include:

- Concurrent equivalent intent `01a27932-3deb-73a8-a27a-1a47fa47bdcf`.
- Published saved result and review `01a27932-8438-72f0-891b-708bbd8a7754`.
- Cancelled refresh `01a27932-c65b-7152-8f2d-3bb399c7571b`.
- Warehouse-scope refresh `01a27932-cbf4-775f-afb8-2fb9520d1d74`.
- Issue, reversal, valued returns, and transfer runs `01a27932-fba9-75d9-93d4-3362792478e6`, `01a27933-4052-7ad8-b076-b35363340eeb`, `01a27933-422f-7372-b8f5-92b6373a0806`, and `01a27933-4ab0-7878-8325-a7739e5697c5`.
- Source-revocation run `01a27933-75a0-78d6-8cd1-8a0a433b4f24` and failed lifecycle refresh `01a27933-9fba-7251-854c-59de996208eb`.

The separate real inventory-value oracle was independently reconciled from a 20 EGP receipt plus a posted 1.25 EGP value-only correction. Expected and persisted carrying value were **21.25 EGP**, with quantity and on-hand both remaining **1**.

## Final screenshots

All images below were captured after the final UI corrections and inspected. They show real persisted seed and acceptance data.

| Journey | Screenshot |
|---|---|
| Arabic desktop workspace and saved result | [ar-desktop.png](screenshots/ar-desktop.png) |
| Prioritized recommendations | [ar-recommendations.png](screenshots/ar-recommendations.png) |
| Shortage recommendation and evidence | [ar-shortage-evidence.png](screenshots/ar-shortage-evidence.png) |
| Financially authorized value view | [ar-financial-values.png](screenshots/ar-financial-values.png) |
| Cost-restricted user view | [ar-financial-restricted.png](screenshots/ar-financial-restricted.png) |
| Previous result while refresh is active | [ar-refresh-active.png](screenshots/ar-refresh-active.png) |
| Newly published result | [ar-refresh-published.png](screenshots/ar-refresh-published.png) |
| Previous result retained after failed refresh | [ar-refresh-failed-preserved.png](screenshots/ar-refresh-failed-preserved.png) |
| English desktop | [en-desktop.png](screenshots/en-desktop.png) |
| Arabic mobile, 390 px | [ar-mobile-390.png](screenshots/ar-mobile-390.png) |

## Boundaries and approval

No known material defect remains in the bounded correction assignment. Historical stock reconstruction and historical FX, warehouse-level carrying-value allocation, financial turnover without compatible cost history, supplier-arrival prediction, and slow-movement thresholds without approved policy remain suppressed or deferred. Optional-source timeout handling has injected-failure evidence; a live outage drill is not claimed. Million-scale capacity and production certification were not run.

Explicit Product Owner review and any operational approval remain outstanding. Production exposure remains disabled. This delivery does not declare `MODULE COMPLETE`.
