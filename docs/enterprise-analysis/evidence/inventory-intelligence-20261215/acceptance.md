# Inventory Intelligence — local acceptance

Date: 2026-12-15 (Africa/Cairo). Baseline: `5d10204b22d2c49ab9f7ddaef6fba3d9fec79360`. Tested source tree: `d1fe323595f6d253950b42827347bec5e9d9622f` (Git tree with the final production, test and skill changes staged; documentation updates follow). The delivery commit contains the same source.

**Disposition: NOT COMPLETE.** The supported analysis workflows and the evidence below passed locally. A valued Sales return exposed a pre-existing owner integration limitation described below. Human Product/Operational approval and production certification remain separate.

## Scope and governance

The Inventory Intelligence specification is [here](../../INVENTORY_INTELLIGENCE_SPECIFICATION.md). The root and scoped manuals, Product Engineering Principles, backend, analysis and frontend architect skills, and canonical Inventory and affected owner packs governed the combined work. The implementation follows the existing Analysis worker and publication lifecycle, typed owner reads, scoped permissions and saved-result-first UI.

The workspace exposes physical/free/reserved/restricted stock, expiry, negative stock, observed movement, value where authorized, coverage, supported demand and supply, and review candidates for shortages, purchase needs/duplicates, redistribution, expiry, restricted stock, transfers, reservations, adjustments and nonmoving capital. Recommendations do not execute transactions. Source completeness is explicit; a transient optional-owner failure discards that owner's partial population and suppresses dependent purchasing decisions. Mandatory Inventory, authorization, invalid snapshot and population-limit failures still fail closed.

## Local verification

| Gate | Result |
|---|---|
| Full Analysis suite on migrated PostgreSQL | **68/68 PASS**, 0 skipped, including 16 PostgreSQL cases |
| Inventory Intelligence analyzer | **21/21 PASS**, including three injected mid-page owner timeouts; these are unit fault injections, not a live database outage drill |
| Real API, worker, PostgreSQL, Vite and Chromium | **2/2 PASS**; 346 ordered migration scripts and canonical Development Seed, isolated admin/runtime roles |
| Frontend | **334/334 PASS** and typecheck, architecture/localization PASS in the earlier unchanged frontend production snapshot |
| API drift / module manifests / migration policy / release controls | **66 paths / 33 manifests / 349 SQL files / 73 controls PASS**, previously verified; API shape and migrations unchanged in the final correction |
| API and AnalysisWorker Release builds | **PASS**, 0 warnings / 0 errors after final backend changes |

Commands: `dotnet test backend/Tests/Modules/Analysis/AnalysisTests.csproj -c Release --no-restore -m:1 --filter FullyQualifiedName~InventoryIntelligenceAnalyzerTests`; `dotnet build backend/Api/Api.csproj -c Release --no-restore -m:1`; same for `backend/AnalysisWorker/AnalysisWorker.csproj`. The existing disposable PostgreSQL runner applied migrations and seed, ran `pnpm exec playwright test tests/e2e/inventory-intelligence-real-stack.spec.ts --workers=1`, stopped the owned services, then ran `dotnet test backend/Tests/Modules/Analysis/AnalysisTests.csproj -c Release --no-build -m:1` with the separate analysis runtime/admin connections. The runner removed its owned container and bind storage.

## Actual runtime evidence

- Concurrent equivalent intent: `01a2771f-b8df-72e9-aebc-2fe0703d6d6a`. Explicit saved UI result and persisted review: `01a2771f-c8b8-793b-9f29-eeb4fb4d7b3e`. Visit, reload and presentation filters submitted no jobs; concurrent requests shared one run. Every emitted recommendation resolved to persisted evidence; the evidence page stayed within 500 rows.
- Cancelled refresh `01a2771f-f3c8-7895-8a0a-8435bac68ccd` and authorization-failed refresh `01a27720-4ac3-7762-b900-f133537b65f0` preserved the prior result in the browser. Revocation denied result, evidence, recommendation reads and review with 403; foreign-entity access was denied.
- In-session warehouse switch `01a2771f-f764-721e-aafa-7723a1e8d054` did not start a run until explicitly requested; the saved scoped result carried the selected warehouse and omitted entity-level value.
- Real issue, reversal, Sales return and instant transfer: issue run `01a27720-0edd-798d-a1ee-3e1a1b24cbc7`, return `01a27720-2c62-767a-8a27-8b7f02329ece`, transfer run `01a27720-317f-7e5b-9195-e593083c68e8`. Independent stock checks proved 0.75 / 0.25 after transfer. The issue was counted, its reversal and transfer were excluded, and a separate non-valuated Sales return increased the matching-unit return metric by one.
- Real valued receipt: 20 EGP plus a separately approved 1.25 EGP correction = **21.25 EGP**; independent SQL verified quantity and on-hand remained 1, and the persisted entity metric matched.
- Inspected [Arabic desktop](screenshots/ar-desktop.png), [Arabic recommendations](screenshots/ar-recommendations.png), [English desktop](screenshots/en-desktop.png), [Arabic mobile](screenshots/ar-mobile.png). Matching [API](logs/api.log), [worker](logs/worker.log), [Vite](logs/vite.log) and [Analysis test](logs/analysis-tests.log) logs are retained. API logs include local broker-unavailable retries; the Analysis worker and publication path completed independently.

## Independent numerical and safety oracles

| Oracle | Result |
|---|---|
| Physical 100 = free 60 + reserved 20 + QualityHold 15 + Damaged 5 | PASS, analyzer fixture |
| Demand 80 − linked reservation 50 − free 10 = uncovered 20 | PASS, Sales and Manufacturing fixtures |
| Redistribution bounded by destination need and source surplus | PASS, independent fixture |
| Open PO without promised date stays undated | PASS |
| Transfer, return, reversal and issue classification | PASS, real owner operations as described above |
| Positive expired lot vs zero balance | PASS, analyzer fixture |
| Missing source/value and unsupported dates | PASS for tested suppression; optional owner timeout tests discard partial pages and do not generate purchase-need recommendations |
| Historical stock/FX, warehouse value allocation, turnover, arrival prediction and unapproved slow-moving threshold | Suppressed or deferred; no invented values or policy |

## Remaining owner limitation

A real Sales return for a perpetual-valued product returned HTTP 400 `sales.return_cross_module_failed`. Sales currently passes no unit cost to `ReceiveReturnAsync`, while Inventory requires it for valued returns. The successful classification fixture therefore uses a separate non-valuated product. Inventory Module 13 §171 and test §430 require the appropriate original/carrying context; a governed return-cost policy and the original issue allocation must be supplied by the owning workflow before claiming valued-return acceptance. This analysis does not invent a return cost or alter Sales accounting. This is an upstream owner workflow issue, not evidence that a missing return was posted.

Sales/Collections financial baseline evidence remains historical and was not rerun: their formulas were unchanged. POS completed checkout is fulfilled, not outstanding demand; physical consumption is represented by Inventory issues. No production exposure or `MODULE COMPLETE` claim is made.
