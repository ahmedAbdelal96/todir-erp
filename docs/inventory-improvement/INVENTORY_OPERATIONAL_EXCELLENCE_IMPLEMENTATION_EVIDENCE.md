# Inventory Operational Excellence — Implementation Evidence

## Evidence identity

- Starting SHA: `19b6db52769bb1a392632315ea55eac8fbe1ee1e`.
- Verified continuation source SHA: `244becbbe18630d8ff6188b2439b889676051bde`.
- Verification date: 2026-12-08, Africa/Cairo.
- Execution mode: local Windows machine only.
- Database: disposable PostgreSQL database `todir_inventory_impl_20261208`; shared volumes were not reset.
- Latest runtime database: disposable PostgreSQL database `todir_inventory_acceptance_20261208`; canonical migration and development seed completed with 320 ordered scripts and the seeded traceability lot.
- Runtime roles: PostgreSQL admin was used only for disposable setup/seed tests; application tests used the non-superuser runtime role with RLS.
- Browser evidence: `artifacts/inventory-implementation-20261208/screenshots/`.

## Commands and results

| Gate | Command/result |
|---|---|
| API Release build | `dotnet build backend/Api/Api.csproj -c Release --no-restore` — PASS |
| Inventory PostgreSQL | `dotnet test backend/Tests/Modules/Inventory/InventoryTests.csproj -c Release --no-restore` with `TODIR_INVENTORY_TEST_CONNECTION` — 15 passed, 0 failed |
| Ledger owner regression | `dotnet test backend/Tests/Modules/Ledger/LedgerTests.csproj -c Release --no-restore` — 56 passed, 0 failed |
| Catalog owner regression | `dotnet test backend/Tests/Modules/Catalog/CatalogTests.csproj -c Release --no-restore` — 18 passed, 0 failed |
| FinanceBase owner regression | `dotnet test backend/Tests/Modules/FinanceBase/FinanceBaseTests.csproj -c Release --no-restore` — 35 passed, 0 failed |
| Architecture | `dotnet test backend/Tests/Architecture/ArchitectureTests.csproj -c Release --no-restore` — 23 passed, 0 failed |
| Seed/migration | `dotnet test backend/Tests/SeedData/SeedDataTests.csproj -c Release --no-restore` — 9 passed, 0 failed |
| Frontend TypeScript | `pnpm --dir frontend run typecheck` — PASS |
| Frontend Release build | `pnpm --dir frontend run build` — PASS; Vite emitted existing large-chunk warnings only |
| Real browser | Latest local reruns: mobile/English test passed; the desktop test did not produce a reliable final pass (one run exited Chromium with code `3221226505`, another timed out loading the direct traceability route). The earlier 2/2 result is retained as historical evidence only and is superseded for final acceptance by this latest source/seed change. |

## Latest continuation evidence

- Same-warehouse transfer validation was exercised by `SameWarehouseDistinctLocationsAreValidTransferPositions`: distinct locations are accepted and identical source/destination locations are rejected.
- The transfer dialog now opens with blank product/warehouse/quantity/UOM choices, Catalog-owned UOMs, explicit location choices where applicable, visible operational/posting dates, one stable idempotency key per dialog intent, and a stable source document identity.
- `dotnet build backend/DbMigrator/DbMigrator.csproj -c Release --no-restore` passed after adding the canonical zero-balance `LOT-SEED-001` traceability fixture. The existing stock oracle is unchanged.
- `pnpm --dir frontend run build` passed before the final browser reruns; the subsequent typecheck attempt terminated with a host memory allocation failure (`VirtualAlloc ... errno=1455`), not a TypeScript diagnostic. It must be rerun on a stable host before acceptance.

The first Catalog and SeedData attempts intentionally failed because the test-specific local connection variables were absent. They were not source failures; reruns with the approved disposable admin/runtime connections passed completely. No credentials are included in this evidence.

## Real-stack browser evidence

The Playwright test used real authentication, real API responses, real PostgreSQL data, and no `page.route` financial/auth mocks.

- [Arabic overview](../../artifacts/inventory-implementation-20261208/screenshots/01-overview-ar.png): server aggregate KPIs and populated balance table.
- [Arabic balances](../../artifacts/inventory-implementation-20261208/screenshots/02-balances-ar.png): bounded authoritative balance details.
- [Arabic locator](../../artifacts/inventory-implementation-20261208/screenshots/03-locator-ar.png): real locator workspace.
- [Arabic transfer form](../../artifacts/inventory-implementation-20261208/screenshots/04-transfer-modal-ar.png): blank, source-driven transfer form with explicit dates and no arbitrary warehouse/quantity/UOM defaults.
- [Arabic transfers](../../artifacts/inventory-implementation-20261208/screenshots/04-transfers-ar.png): truthful empty state because no transfer record exists in the fixture.
- [Arabic traceability](../../artifacts/inventory-implementation-20261208/screenshots/05-traceability-ar.png): real lot rows with Catalog-resolved product labels/SKUs and actual dates/statuses.
- [Arabic mobile receive](../../artifacts/inventory-implementation-20261208/screenshots/06-receive-mobile-ar.png): required fields are blank/explicit; no invented quantity, warehouse, UOM, source, or currency.
- [English mobile](../../artifacts/inventory-implementation-20261208/screenshots/07-overview-mobile-en.png): English navigation and no document-width overflow.

The screenshots were regenerated after the last frontend correction and visually inspected. The real test asserts populated overview rows, populated traceability rows, truthful transfer empty state, mobile dialog visibility, English navigation, Arabic navigation absence in English mode, and `scrollWidth <= innerWidth + 1`.

## Finding disposition

| Finding | Disposition in this delivery | Evidence |
|---|---|---|
| INV-01 | Corrected; real lots/serials API and browser traceability rows | `ListLotsAsync`, `ListSerialsAsync`, Playwright traceability assertion |
| INV-02 | Corrected for fabricated values; detail lineage still needs full mutation fixture | detail modal source review + browser traceability |
| INV-03 | Corrected demo/local lifecycle; full ship/receive transition fixture remains open | bounded transfers API + truthful empty browser state |
| INV-04 | Corrected demo/local lifecycle; full owner-linked reservation lifecycle remains open | bounded reservations API + Inventory 14/14 |
| INV-05 | Corrected demo/local lifecycle; approval/posting separation needs independent matrix | bounded adjustment API + Inventory 14/14 |
| INV-06 | Corrected fake opening list; full posting evidence remains open | movement-history-backed opening tab |
| INV-07 | Corrected UI fallback identity and Catalog lookup; alternate-UOM authorization fixture open | frontend typecheck/build + Inventory/Catalog suites |
| INV-08 | Corrected fixed UOM selection in affected forms; frozen conversion end-to-end open | Catalog 18/18; no complete owner fixture |
| INV-09 | Corrected constant source identity in manual reservation form; source-linked lifecycle open | code review + typecheck |
| INV-10 | Removed hardcoded SAR/quantity defaults; cost-owner and non-valuated owner fixtures open | code review + browser form evidence |
| INV-11 | Stable client command identities added to affected forms; lost-response/conflict matrix open | Inventory 14/14; no full cross-owner retry matrix |
| INV-12 | Corrected and reproduced by PostgreSQL test | `PhysicalCountSnapshotCreatesUniqueLinesForEveryBalance`, Inventory 14/14 |
| INV-13 | Not fully closed; transfer identity/position edge matrix open | repository path exists; no complete executable oracle |
| INV-14 | Not fully closed; branch/warehouse transition authorization and revocation open | existing guards preserved; no complete API matrix |
| INV-15 | Corrected summary/detail split; >500-position last-row fixture open | `GetBalanceSummaryAsync`, bounded list API, Inventory 14/14 |
| INV-16 | Corrected read-side mutation; worker expiry exact-once fixture open | `ReadPathsDoNotExpireReservationsOrWriteOutbox`, Inventory 14/14 |
| INV-17 | Partially corrected with bounded owner lists; complete batched multi-variant contract open | list endpoints and bounded tests |
| INV-18 | Not fully closed; Sales/POS alternate-UOM source identity fixture open | existing contracts preserved |
| INV-19 | Not fully closed; valued Purchasing/Manufacturing source-owner fixture open | FinanceBase 35/35; no complete owner fixture |
| INV-20 | Not fully closed; return purpose/lineage fixture open | no unsupported claim |
| INV-21 | Not fully closed; count approval/cutoff separation matrix open | existing policy paths preserved |
| INV-22 | Not fully closed; blind/batch/large-count workflow open | real count collision correction only |
| INV-23 | Not fully closed; authorized disposition path open | expiry guard preserved; no global relaxation |
| INV-24 | Corrected fail-closed mixed-currency aggregation; complete ledger/date reconciliation open | Inventory 14/14 + FinanceBase 35/35 |
| INV-25 | Not fully closed; owner promised-date fixture open | no fabricated date added |
| INV-26 | Corrected arbitrary form defaults | browser mobile form + frontend typecheck/build |
| INV-27 | Corrected by adding an unmocked real-stack test | 2/2 Playwright |
| INV-28 | Partially closed; full cost redaction/revocation/warehouse scope matrix open | architecture 23/23 and existing guards; no blanket claim |

## T01–T48 oracle reconciliation

`PASS` below means the exact independent oracle was executed in this delivery. `PARTIAL` means related coverage exists but the complete oracle was not executed. `NOT RUN` means no acceptance claim is made.

| IDs | Disposition |
|---|---|
| T01–T02 | PARTIAL — related inventory/catalog behavior exists; exact independent quantity/UOM fixture not run. |
| T03 | PARTIAL — existing idempotency coverage plus stable UI keys; lost-response and changed-payload owner matrix not run. |
| T04–T15 | NOT RUN as complete independent owner workflows. |
| T16 | PASS — multi-position snapshot created two unique lines and preserved both variants. |
| T17–T21 | NOT RUN as complete count/approval/concurrency workflows. |
| T22 | PARTIAL — read paths proved no expiry write/outbox mutation; exact expiry worker transition oracle not run. |
| T23 | PARTIAL — aggregate and bounded detail separation implemented; >500-position fixture not run. |
| T24–T26 | PARTIAL — RLS and existing guard suites pass; complete branch/warehouse/cost/revocation API matrix not run. |
| T27–T33 | NOT RUN as complete source-owner financial workflows. |
| T34 | PARTIAL — mixed-currency fail-closed aggregation corrected; independent mixed-unit/currency oracle not run. |
| T35–T37 | PARTIAL — truthful empty state, real read paths, and simple/complex form paths are covered; failure/restart/effort matrix not run. |
| T38–T40 | NOT RUN. |
| T41 | PARTIAL — fresh disposable migration/seed and lease tests pass; forward-upgrade proof not rerun in this delivery. |
| T42 | PRESERVED BASELINE — Sales 2,200 EGP and Collections exact oracle are existing accepted evidence; not rerun by this Inventory-specific fixture. |
| T43 | PARTIAL — affected owner suites listed above pass; disabled optional-module runtime matrix not run. |
| T44 | PARTIAL — AR desktop/mobile and EN mobile inspected; scanner/keyboard and every workflow state not run. |
| T45–T46 | NOT RUN. |
| T47 | PARTIAL — Inventory/Ledger/FinanceBase suites pass; independent signed movement/control reconciliation not run. |
| T48 | PARTIAL — read-only no-write test passes; concurrent analytical/operational contention measurement not run. |

## IN00–IN35 and performance boundary

The canonical IN00–IN35 requirements remain applicable. This delivery proves the corrected count identity, bounded read surfaces, server aggregate, read/write separation, Catalog identity, local real-stack screens, RLS-backed owner suites, and migration/lease gates. It does not claim IN00–IN35 completion for unexecuted cross-module workflows, large populations, authorization transitions, or performance.

No mutation p50/p95/p99 baseline, 1/20/100-line effort study, 1,000+ count run, >500-position fixture, or millions-scale IN33 envelope was executed here. Therefore no production capacity or performance certification is claimed.

## Preserved financial and external boundaries

- Existing Sales 2,200 EGP and Collections `622,815 debit / 30,550 credit / 592,265 signed net` oracles remain unchanged and are not recalculated from Inventory UI data.
- Existing Ledger worker recovery is green at 56/56 with the real local broker credentials and no duplicate journal/outbox rows in the acceptance test.
- No new financial formula, tax policy, or owner-module posting behavior was invented.
- No GitHub Actions, cloud environment, production deployment, shared-volume reset, credential reset, or RLS weakening was used.

