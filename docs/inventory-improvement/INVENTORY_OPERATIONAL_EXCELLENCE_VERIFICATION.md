# Inventory Operational Excellence — Local Design Verification

Date: 2026-12-08 (Africa/Cairo)  
Baseline: `160b6a5e7f6a31ff339081a52f50d114069f3bf7`  
Execution: local Windows host, Docker PostgreSQL, real API, real Vite frontend  
Disposition: `DESIGN_VERIFICATION_COMPLETE`  
Implementation readiness: `NOT READY`

## Scope and authority

This report verifies the supplied working study against the repository and a fresh disposable local PostgreSQL database. The study was supplied at `docs/INVENTORY_OPERATIONAL_EXCELLENCE_STUDY.md`; the requested nested path `docs/inventory-improvement/INVENTORY_OPERATIONAL_EXCELLENCE_STUDY.md` does not exist. The supplied study was read without modification and remains a user-supplied untracked file.

The governing references were:

- `AGENTS.md`, `PRODUCT_ENGINEERING_PRINCIPLES.md`, `backend/AGENTS.md`, `frontend/AGENTS.md`.
- `.agents/skills/erp-analysis-architect/SKILL.md` and `.agents/skills/erp-frontend-architect/SKILL.md`.
- `docs/modules/13_ERP_SAAS_INVENTORY_REQUIREMENTS_AND_TECHNICAL_DESIGN_PACK.md`.
- The supplied `INVENTORY_OPERATIONAL_EXCELLENCE_STUDY.md`.

No production code, migration, API contract, seed, frontend implementation, or workflow was changed. The only governed change from this verification is this evidence report. A temporary real-stack Playwright probe was created, executed, and removed; it is not part of the delivered change.

## Local environment and fresh database

Docker was healthy without destructive recovery: PostgreSQL container `todir-postgres-1` was healthy on `127.0.0.1:15432`; Redis, RabbitMQ, ClamAV, and MinIO were also running. A new disposable database `todir_inventory_verify_20261208` was created without deleting or resetting any shared volume or business database.

Canonical migration and seed command:

```text
dotnet run --project backend/DbMigrator/DbMigrator.csproj -- --seed development
```

Result: `Development Seed Ready (version 2026-10-10)` and `Applied or verified 320 ordered platform scripts from 29 module manifests.` The seeded database contained inventory rows across the owned schema (`warehouse`, `product_inventory_profile`, `stock_movement_entry`, `reservation`, `physical_count`, and `count_line`). The API ran on `http://127.0.0.1:5080`, the Vite frontend on `http://127.0.0.1:5173`, and `/health` plus `/health/ready` both returned HTTP 200.

RabbitMQ was intentionally not used by the read-only browser probe; no worker acceptance is claimed by that probe.

## Finding-by-finding disposition

`C` = confirmed by source or runtime, `R` = reproduced on the fresh database, `U` = unresolved/needs implementation or owner policy, `D` = disproven by the inspected path, `P` = partial evidence only.

| Finding | Evidence and disposition |
|---|---|
| INV-01 | **C/P — confirmed defect.** `frontend/modules/inventory/features/traceability/traceability-tab.tsx:50-116` contains fixed lot/serial rows and local fabricated quantities/warehouses. The real Arabic traceability screenshot displayed seeded-looking lots rather than proving a fully authoritative read path. |
| INV-02 | **C — confirmed defect.** `lot-detail-modal.tsx:23,125,147-179` and `serial-detail-modal.tsx:24,95,126` contain fixed purchase-document, location, and date examples. |
| INV-03 | **C — confirmed defect.** `transfers-tab.tsx:49-55` initializes `trf-seed-001` and describes sample tracked transfers. No real transfer acceptance was executed in this verification. |
| INV-04 | **C — confirmed defect.** `reservations-tab.tsx:39-45,73-82` initializes `res-seed-001` and local-only reservation data. |
| INV-05 | **C — confirmed defect.** `adjustments-tab.tsx:57-93` contains seeded adjustment rows and local lifecycle handlers rather than evidence of an authoritative mutation path. |
| INV-06 | **C — confirmed defect.** `opening-tab.tsx:34-38` contains `INV-SEED-OPEN-001`, a fixed warehouse, and a fixed quantity. |
| INV-07 | **C — source-confirmed risk.** Issue/status paths use fixed/fallback product identity and must resolve the product through the real Catalog contract. Runtime negative/status authorization was not executed. |
| INV-08 | **C — source-confirmed risk.** Receipt/opening defaults use fixed UOM behavior; the canonical pack requires a frozen conversion snapshot. Real alternate-UOM owner workflows remain unproven. |
| INV-09 | **C — confirmed defect.** `reservations/reserve-modal.tsx:31-32,55` defaults the first warehouse and uses a constant all-zero/one source document GUID. |
| INV-10 | **C — confirmed defect.** `receive-stock-modal.tsx:39,41,45,92-94` and `opening/post-opening-modal.tsx:33-37` default the first warehouse, quantity, and `SAR`; cost/source fields are conditional rather than derived from the owning source. |
| INV-11 | **C — confirmed defect.** The UI creates a new idempotency key for each submit; exact retry-after-lost-response semantics are not proven by the current browser test. |
| INV-12 | **C/R — reproduced defect.** `InventoryRepository.cs:825-839` generates one GUID for `$4` and inserts it for every selected count line. A temporary real PostgreSQL probe calling `CreatePhysicalCountAsync` with five balances failed deterministically with SQLSTATE `23505`, constraint `count_line_pkey`. This is a mandatory implementation defect. |
| INV-13 | **P/U.** Repository validation checks active warehouse/location and receive/pick capability (`InventoryRepository.cs:1468-1475`), but branch/warehouse authorization and all transfer edge cases were not independently exercised. |
| INV-14 | **P/U.** Some routes use entity-scoped `AccessAsync` while warehouse mutations use `WarehouseAccessAsync`. The code has a branch-aware path, but cross-branch, branchless, revocation, and transition tests are still required. |
| INV-15 | **C — confirmed design defect.** `InventoryRepository.cs:580-610,727-738` caps balances, batch availability, and stock-as-of reads at 500. Overview KPIs are therefore not proof of a complete population when more rows exist. |
| INV-16 | **C — confirmed design defect.** `GetBalancesAsync` and `GetBatchAvailabilityAsync` call `ExpireReservationsAsync` before reading. A read must not mutate state; expiry belongs to an explicit worker/command boundary. |
| INV-17 | **C — confirmed design defect/risk.** Batch availability accepts one `ProductVariantId` and caps warehouse rows at 500 (`InventoryRepository.cs:592-610`). Large multi-variant and complete-population semantics remain unproven. |
| INV-18 | **P/U.** Sales, POS, Purchasing, Manufacturing, Service, Projects, and FixedAssets consumers were mapped statically, but real source identity and fulfillment/return workflows were not all executed in this design-only mission. |
| INV-19 | **P/U.** `ApplyValuationAsync` enforces unit cost for perpetual Receipt/Return/Opening and defaults missing currency to `XXX` (`InventoryRepository.cs:2007+`). Owner-module cost/currency contracts need real fixtures; no fabricated cost acceptance is claimed. |
| INV-20 | **U.** Return-to-receipt delegation may collapse source purpose. The proper source lineage contract and return semantics require an implementation fixture. |
| INV-21 | **C/P.** Physical count posting writes adjustment movements while adjustment approval is a separate route. Separation-of-duties and approval-bypass coverage is not complete. |
| INV-22 | **C — confirmed UX/control gap.** The count surface is line/refetch oriented and does not demonstrate blind-count, batch scan, snapshot, or large-count usability. |
| INV-23 | **C — confirmed policy gap.** `ValidateTraceabilityAsync` (`InventoryRepository.cs:1805-1827`) rejects expired/inactive lots for all normal paths. An explicit authorized scrap/disposition path is not shown. |
| INV-24 | **C — confirmed financial defect.** `GetValuationAsync` (`InventoryRepository.cs:613-623`) uses `max(currency_code)` and `max(costing_method)` while aggregating values; this is not a valid multi-currency reconciliation rule. |
| INV-25 | **C — confirmed policy risk.** Manufacturing expected supply dates are derived from order dates in the current path; actual production/receipt date semantics require an owner fixture. |
| INV-26 | **C — confirmed UX defect.** Receive, issue, opening, and reservation forms default the first warehouse, arbitrary quantities, `SAR`, and fixed/optional source fields. This contradicts source-driven and configuration-driven defaults. |
| INV-27 | **C — confirmed evidence defect.** `frontend/tests/e2e/inventory-flow.spec.ts` mocks authentication, context, authorization, module availability, and inventory APIs. It is not real-stack proof. |
| INV-28 | **P/U.** Routes are permission-guarded and the frontend manifest audit passes, but cost restriction, warehouse/branch boundaries, backend fail-closed behavior, and revocation were not all run as real API journeys. |

## Confirmed runtime evidence

The real local browser probe logged in through the real API, selected the Atlas legal entity, and inspected these real routes without API mocks:

| Surface | Result |
|---|---|
| `/inventory` overview | Arabic RTL populated overview; six active stock items, two reserved items, two low/critical items, one in-transit item, and one negative-stock alert were visible. Navigation and the canonical high-contrast shell rendered. |
| `/inventory/balances` | Real stock table with product, warehouse, on-hand, reserved, available, and status columns. |
| `/inventory?tab=warehouses` | Real warehouse/location table with codes including `CAIRO-DC`, `COUNT-*`, `EXP-*`, `IR-*`, `LIFE-*`, and `MAIN`. |
| `/inventory/movements` | Real permanent movement ledger with dates, operation IDs, movement type, product, warehouse/location, signed quantity, and status. |
| `/inventory/traceability` | Real populated lot table with production/expiry dates, supplier reference, status, and details action. |
| Overview → `استلام مخزني` | Real modal opened in 1,215 ms. The screenshot exposes the currently defaulted quantity `10`, currency `SAR`, first warehouse, and optional reference, which is evidence for INV-10/26 rather than acceptance of that behavior. |

Screenshots were captured after the final probe and inspected individually:

- [overview Arabic](../../artifacts/inventory-verification-20261208/screenshots/01-overview-ar.png)
- [balances Arabic](../../artifacts/inventory-verification-20261208/screenshots/02-stock-ar.png)
- [warehouses Arabic](../../artifacts/inventory-verification-20261208/screenshots/03-warehouses-ar.png)
- [history Arabic](../../artifacts/inventory-verification-20261208/screenshots/04-history-ar.png)
- [traceability Arabic](../../artifacts/inventory-verification-20261208/screenshots/05-traceability-ar.png)
- [receipt entry Arabic](../../artifacts/inventory-verification-20261208/screenshots/06-receive-entry-ar.png)

The probe passed `1/1` in 10.7 seconds. It proves populated read surfaces and shell rendering only; it does not prove mutating receipt, issue, transfer, count, reservation, valuation, authorization, worker, or cross-module acceptance.

## Dependency and impact matrix

| Owner/consumer | Contract or event | Database ownership | Impact requiring implementation proof |
|---|---|---|---|
| Catalog | `catalog.product`, `catalog.quantity-conversion`; product/UOM resolution | `foundation_catalog` | Product nature, base UOM, frozen conversion factor, no stock truth in Catalog. |
| FinanceBase | `finbase.money` and financial context | foundation FinanceBase | Currency and decimal policy; no arbitrary `SAR`/`XXX` defaults. |
| Ledger | `ledger.semantic-facts`; inventory valuation facts | `foundation_ledger` | Signed quantity/value facts, posting atomicity, reconciliation, period locks. |
| Sales | `inventory.availability`, `inventory.reservation`, `inventory.issue`; consumes `StockIssuedV1`, `ReservationReleasedV1` | `business_sales` owns sales documents | Partial fulfillment, reservation identity, return lineage, no direct inventory-table reads. |
| POS | `inventory.issue`; payment and invoice contracts | `business_pos` owns POS | Anonymous/named sale, offline recovery, one stock issue, duplicate protection. |
| Purchasing | Purchase receipt/return source contracts | `business_purchasing` owns purchase documents | Partial receipt, quality hold, return credit versus physical stock. |
| Manufacturing | availability/reservation/valuation; consumes stock events | `business_manufacturing` | Component issue, output receipt, UOM/cost/source identity, production dates. |
| Quality | `inventory.receipt`, `inventory.status`; consumes receipt/output/return events | `business_quality` | Hold/release/disposition; no implicit release on inspection pass. |
| Service | `inventory.history`; consumes issue/consume/return events | `business_service` | Parts consumption/return and service charge lineage. |
| Projects | `inventory.history`; consumes issue/reversal events | `business_projects` | Project cost fact, reversal, asset candidate without duplicate issue. |
| FixedAssets | `inventory.history`; consumes `StockIssuedV1` | `business_assets` | Capitalization and source identity; cost visibility. |
| Accounting/Planning | valuation/reconciliation/history | `business_accounting`, `business_planning` | Currency-separated valuation, ledger control totals, historical reporting. |
| API/Worker | Inventory REST routes and outbox events | Inventory owns `business_inventory` | Permission scope, mutation boundaries, outbox durability, read-only query behavior. |
| Frontend | inventory routes and permission guards | no database ownership | Real API state, no demo rows, no local fake mutations, Arabic/English and simple/advanced UX. |

The static manifest graph confirms Inventory owns `business_inventory` and publishes stock/reservation facts. Sales, POS, Purchasing, Manufacturing, Quality, Service, Projects, FixedAssets, Accounting, and Planning consume explicit contracts or events; no approved consumer should query Inventory tables directly. The current source graph is therefore materially broader than the study’s initial static review and must be used for implementation sequencing.

## Canonical pack reconciliation

The proposed study is directionally aligned with the canonical pack on warehouse ownership, immutable movement history, rebuildable balances, reservations separate from on-hand, optional location/lot/serial complexity, valuation separation, source-driven integrations, RLS, permissions, outbox, and progressive disclosure. The following are exact current contradictions or missing gates:

1. Demo/local state in traceability, transfers, reservations, adjustments, opening, and detail dialogs contradicts the pack’s permanent-history and source-driven rules (sections 40–60, 227, 554–559).
2. The count-line shared ID contradicts the count model’s unique line identity and snapshot requirements (sections 110–126; IN16).
3. First-array warehouse, arbitrary quantity, `SAR`, and constant source defaults contradict configuration/defaulting and no-manual-re-entry rules (sections 106–150, 192–204, 551–556).
4. Read-triggered expiry contradicts read-only query and transactional consistency boundaries (sections 50–52, 297, 305–308).
5. Hard 500 limits without complete aggregate metadata contradict bounded pagination and complete availability/read-model expectations (sections 182–185, 273–289, 367–370).
6. `max(currency_code)` is incompatible with currency-separated valuation and ledger reconciliation (sections 136–170, 209–213).
7. Generic entity access on some operations is insufficient proof of warehouse/branch/location authorization and separation of duties (sections 241–246, 369–375, IN32).
8. Universal expired-lot rejection lacks the governed disposition path required by the operational/quality boundary (sections 88–103, 150–159, 365–366).

Locked decisions that must be resolved in implementation design, not guessed:

- count mode, snapshot/live behavior, blind-count visibility, approval threshold, and concurrent movement policy;
- expired-lot authorized disposition/scrap workflow;
- exact branchless warehouse access and cross-legal-entity transfer policy;
- Service/Quality ownership of part issue, hold, release, return, and cost lineage;
- supported costing/currency combinations and historical valuation treatment;
- operational large-count and large-opening envelope.

The pack’s implementation sequence `IN00`–`IN35` (lines 5700–5735) and exit gates (lines 5740–6043) remain prerequisites. This report does not mark any of those gates complete merely because the current 12-test inventory suite passes.

## Regression and quality gates

| Command/suite | Result |
|---|---:|
| Fresh canonical migration + Development Seed | PASS — 320 ordered scripts, seed ready |
| `dotnet test backend/Tests/Modules/Inventory/InventoryTests.csproj -c Release --no-restore` | PASS — 12/12 |
| Temporary real PostgreSQL count-line reproduction | PASS as a defect reproduction — 1/1 expected `23505 count_line_pkey` |
| Catalog owner suite with isolated admin/runtime connections | PASS — 18/18 |
| FinanceBase owner suite | PASS — 35/35 |
| Sales owner suite | PASS — 2/2 |
| POS owner suite | PASS — 32/32 |
| Purchasing owner suite | PASS — 10/10 |
| Manufacturing owner suite | PASS — 16/16 |
| Quality owner suite | PASS — 6/6 |
| Service owner suite | PASS — 5/5 |
| Projects owner suite with isolated connection | PASS — 22/22 |
| Ledger owner suite | **FAIL — 55/56**; the real-worker broker-recovery test did not publish the fresh pending event after recovery. With the required connection set it reproduced as a worker/broker acceptance failure, not an Inventory test failure. |
| Frontend unit/slice suite `pnpm run test:frontend` | PASS — 321/321 |
| Frontend architecture + fixture + localization verification | PASS |
| TypeScript typecheck | PASS |
| API drift | PASS — 64 API paths |
| Backend architecture suite | PASS — 23/23 |
| Release gates | PASS — 73/73 |
| Frontend production build `pnpm --dir frontend run build` | PASS — 2,406 modules transformed |
| Real browser design-verification probe | PASS — 1/1, no mocked financial responses |

The earlier Catalog and Projects failures were configuration failures caused by the tests falling back to the wrong/default PostgreSQL credentials. They were rerun against the isolated database with the governed admin/runtime variables and passed. Ledger’s remaining failure was rerun with both test and worker connections and remained reproducible at the real worker publication assertion.

## T01–T48 oracle reconciliation

| Oracle | Disposition |
|---|---|
| T01 | Partial — existing Inventory unit/integration coverage exercises receipt/issue/reservation projections; the exact independent 100/30/20 oracle was not run. |
| T02 | Partial — Catalog conversion tests pass; no end-to-end alternate-UOM owner fixture. |
| T03 | PASS for the covered real receipt replay/idempotency path. |
| T04 | Partial — concurrency logic exists; exact two-issue race oracle not run. |
| T05–T06 | Partial — costing implementation/tests exist; exact FIFO and moving-average independent fixtures not run here. |
| T07 | Partial — non-valuated/service contracts are present; no full owner fixture. |
| T08–T10 | Partial/PASS for the covered transfer partial-receipt integration; instant transfer and all replay assertions not independently rerun. |
| T11–T15 | Not run as full real workflows; lot/serial policy remains implementation work. |
| T16 | FAIL prerequisite — count-line collision reproduced. |
| T17–T21 | Not run as full count/approval/concurrency workflows. |
| T22 | FAIL prerequisite — read paths mutate via expiry call. |
| T23 | FAIL prerequisite — bounded 500-row source behavior lacks complete aggregate semantics. |
| T24–T26 | Partial — RLS/scope logic is covered by existing Inventory tests; full branch, cost, revocation, and cross-entity API journeys remain. |
| T27–T33 | Not run as complete Sales/POS/Purchasing/Manufacturing/Service/Projects/Assets fixtures. |
| T34–T36 | Partial — decimal/frontend contracts and real read surfaces pass; mixed currency, API error-vs-empty, and restart recovery are not complete. |
| T37 | Partial — simple/complex warehouse data is visible; workflow effort comparison not complete. |
| T38–T40 | Not run; large operation, broker redelivery, and 1,000+ count evidence absent. |
| T41 | PASS for fresh migration/seed/checksum execution. |
| T42 | Preserved contract only; Sales/Collections financial oracle was not rerun in this Inventory design verification. |
| T43 | Partial — manifests, architecture, and owner unit suites pass; disabled optional-module runtime behavior not independently run. |
| T44 | Partial — Arabic RTL desktop screenshots pass visual inspection; English LTR and mobile/scanner/keyboard journeys not run. |
| T45 | Not run. |
| T46 | Partial — real read navigation was measured; 1/20/100-line mutation effort and repeated-entry count were not measured. |
| T47 | Partial — existing Inventory valuation/ledger reconciliation tests pass; full independent signed movement/currency oracle not rerun. |
| T48 | Not run. |

## Performance and user-effort baseline

Measured on the local Development runtime with the seeded database, after login and legal-entity selection:

- `/inventory` first populated overview: 1,850 ms in the final probe run; earlier equivalent runs were 1,975–3,409 ms. The spread is local startup/cache variability, not a capacity claim.
- `/inventory` → `استلام مخزني` modal open: 1,215 ms.
- Full read-surface navigation through overview, balances, warehouses, history, traceability, and entry: 10.7 seconds for the one browser journey.

No mutation was committed, so no fabricated single-line/20-line/100-line effort, database write latency, lock duration, or throughput is reported. A repeatable performance envelope requires the implementation defects above to be corrected first, then controlled seeded workloads and phase measurements must be added.

## Elimination of unnecessary work without weakening controls

The design can safely reduce effort by deriving product/UOM/currency/source identity from Catalog and owning documents, preserving source document and line IDs automatically, defaulting only from explicit legal-entity/warehouse policy, and showing advanced lot/serial/location/cost controls only when the product/warehouse profile requires them. Routine receipt/issue/reservation flows should not add redundant human approvals; physical count, adjustment, negative-stock override, high-risk transfer, and cost-sensitive actions must retain the pack’s separation-of-duties and authorization controls. These are implementation recommendations consistent with the pack, not new product decisions.

## Required implementation prerequisites and remaining risks

Before implementation readiness can be granted:

1. Generate a unique ID per count line and add a real multi-position count regression.
2. Remove demo/local mutation rows and wire all surfaces to authoritative API contracts.
3. Make retry keys durable for the user intent and reject changed payloads under the same key.
4. Move reservation expiry out of read queries.
5. Replace fixed 500 aggregate behavior with bounded, complete aggregate metadata and paged details.
6. Enforce currency-separated valuation and prove costing/ledger reconciliation.
7. Complete warehouse/branch/entity/tenant/cost authorization and revocation tests on the real API.
8. Define and implement count, expired-lot disposition, return lineage, Service/Quality, and branchless-access contracts.
9. Add real owner-module fixtures for Sales, POS, Purchasing, Manufacturing, Service, Projects, FixedAssets, and Accounting.
10. Replace mocked inventory E2E evidence with real API/browser tests, including English, mobile, error/empty distinction, and restart/retry states.

The Ledger worker-recovery failure is recorded separately from Inventory findings and must not be silently waived. It prevents claiming a completely green cross-module regression baseline, but it does not change the Inventory ownership findings.

## Final disposition

`DESIGN_VERIFICATION_COMPLETE` means the supplied study has been independently checked against the actual repository, a fresh local PostgreSQL runtime, real API/browser surfaces, source ownership, and executable regression evidence. It does **not** mean implementation readiness.

`Implementation readiness: NOT READY` because INV-12 is a reproduced data-integrity failure and INV-01–06, INV-09–11, INV-15–17, INV-22–24, INV-26–27 contain confirmed source/design defects or incomplete authoritative behavior. The next authorized work is implementation and regression correction under the canonical Inventory Pack; this verification task did not perform that work.

Evidence was captured after the final verification run and is bound to baseline `160b6a5e7f6a31ff339081a52f50d114069f3bf7`. No frontend or backend production code was changed.
