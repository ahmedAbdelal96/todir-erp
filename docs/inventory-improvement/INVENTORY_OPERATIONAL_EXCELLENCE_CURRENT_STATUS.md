# Inventory Operational Excellence — Current Status

Status: `NOT COMPLETE — implementation evidence delivered for the verified bounded scope`

## Current authoritative continuation — 2026-12-11

The final tested source is `d60f8914f0dd69b298841d9844e9096670a93483`.
Manufacturing valuation now allocates remaining approved Good-output WIP
instead of reusing cumulative cost for each partial report, rejects an already
overallocated state, and removes the remaining Manufacturing variance fallback
to hardcoded EGP. On `todir_inventory_owner_20261211c`, T30, T33 and T46 each
passed **1/1** after the source build; T30 persisted 6-unit output at 15 EGP
and 4-unit output at 10 EGP, with Posted source facts and non-empty balanced
journals. On fresh `todir_inventory_closure_20261211d`, the complete Inventory
suite passed **29/29**. Manufacturing unit tests passed **16/16**.

The delivery remains `NOT_COMPLETE`. The 500-line workload is a bounded local
measurement rather than capacity certification; IN33/IN34, employee effort,
browser revocation/recovery, the remaining owner integrations and IN35 human
operational approval remain open. IN29 remains a governed, non-blocking
deferral.

## Historical bounded closure — 2026-12-10

The current tested source is `4c470662cac43fc15de3c8b64a02bdf64900e5bc`.
Fresh local PostgreSQL evidence now closes the bounded T30 and T33 owner
fixtures: valued Purchasing receipt → Manufacturing consumption/output and an
Inventory reversal across a closed source period into a later Ledger period
both passed **1/1**. The T46/IN33 bounded workload also passed **1/1** and
measured 1/20/100/500-line receipt batches at 495.6/1,626.4/6,192.5/28,409.3
ms, plus eight concurrent hot-product commands and an indexed stock-history
query plan. This establishes a local envelope only; it is not production
capacity and does not complete IN33's larger matrix or the required click/
re-entry/confirmation study. The governed Inventory balance rebuild command
ran against the disposable runtime and committed with changed rows **0**;
IN34 therefore remains PARTIAL pending the complete incident drill matrix.

The authoritative status remains `NOT COMPLETE`: browser revocation/recovery,
remaining individual INV/T/IN rows, full IN33/T46 effort evidence, broader
owner integrations and IN35 human operational approval remain open. No
production certification or `MODULE COMPLETE` claim is made.

## Current continuation (2026-12-10, local)

This is the authoritative current continuation record and supersedes earlier
intermediate checkpoint wording where it conflicts. It is bound to source
commit `0dd6a8b5ac67b24896b2aed3cd51bb75bbd3c9e7` (full SHA recorded in the manifest after commit). No
production code, database volume, GitHub Actions workflow, or production
environment was changed outside the governed local disposable runtime.

- Fresh disposable PostgreSQL runtime `todir_inventory_acceptance_20261210z`
  completed the canonical 328-script migration/seed path with separate admin
  and `erp_app` roles. The browser API used this runtime through local port
  `15433`.
- The complete real-stack Inventory Playwright file passed **9/9** in **34.8s**
  with one Chromium worker and no financial/authentication mocks. This includes
  populated Arabic workspaces, English mobile navigation, instant transfer,
  multi-line shipment plus partial receipt, inline/location-scoped counts,
  blind-count redaction, independent blind-count approval and actual posting,
  and lost-response scanner replay without double counting.
- Fresh browser screenshots `12-transfer-multi-line-partial-ar.png`,
  `13-count-blind-approved-posted-ar.png`, and `07-overview-mobile-en.png`
  were inspected after the run. The Arabic screens show truthful custody and
  `مرحل ومكتمل`; the English mobile screen shows the responsive shell and
  preserved Arabic business data without Arabic navigation labels.
- Fresh disposable runtime `todir_inventory_closure_20261210aa` completed
  canonical migration/seed at **328/328** scripts and the complete Inventory
  PostgreSQL suite passed **28/28 in 53 seconds** with the `erp_app` runtime
  role. This is the current post-change baseline and includes exact T01/T02/T04/
  T12 fixtures plus valued Inventory/Ledger reconciliation assertions.
- T01/T02/T04/T12 targeted PostgreSQL oracles passed on clean disposable fixtures:
  exact 70/20/50 reservation availability then 70 free after release; frozen
  carton factor 12 through reservation/issue/return; and one-of-two concurrent
  issue admission leaving 2 on-hand/free; and quality hold/release preserved
  total 100 while changing Available 85→90 and QualityHold 15→10. T47, IN19, IN22 and IN23 are now
  independently evidenced by the clean valued fixture and are marked bounded
  PASS in the individual ledger.
- Fresh disposable runtime `todir_inventory_acceptance_20261210x` passed the
  Inventory PostgreSQL suite **22/22** using `erp_app`, including the new
  posted-count-line lineage assertion and the independent transfer-stock
  fixture. API Release build passed with `DisableApiPortCleanup=true` because
  the already-running local API owned the governed port; Architecture passed
  **23/23**. Frontend Release build remains PASS; the later E2E-only test-file
  change was exercised by the 9/9 browser run. A sequential TypeScript
  verification with `GOMAXPROCS=1` and `NODE_OPTIONS=--max-old-space-size=768`
  passed cleanly after the current source changes. Manufacturing 16/16,
  FixedAssets 3/3, Planning 6/6, Accounting 8/8, Projects 22/22 and Service
  5/5 owner-module regression suites also passed against the disposable local
  runtime. The filtered Inventory costing/closure unit suite passed 10/10.
  These are regression gates and do not replace the exact open T/IN oracles.
- Fresh disposable runtime `todir_inventory_closure_20261210v` completed
  canonical migration/seed at **328/328** scripts and the complete Inventory
  test project passed **24/24** with `erp_app` after the closure-queue source
  correction. The exact FIFO and Moving Average vectors are included in the
  10/10 costing suite. The transfer fixture compares its pre-existing
  in-transit baseline, avoiding false failure on a reused seeded database.
- The same fresh runtime's large-count case now pages the balance projection
  across ten batches and verifies all 1,000 positions plus the final row;
  targeted acceptance passed **1/1** in **44 seconds**.
- The canonical [Inventory Operational Recovery Runbook](../runbooks/inventory-operational-recovery.md)
  is published and covers projection, valuation, transfer, opening import,
  recalculation/rebuild and RLS incidents. IN34 remains partial until a
  disposable incident drill is executed.

The mission remains `NOT COMPLETE`: the original broad INV-01–28, T01–T48 and
IN00–IN35 queue still contains unexecuted owner-integration, performance and
operational-effort oracles. This continuation closes the listed Inventory
count-line lineage and browser acceptance gaps; it does not promote unrelated
partial evidence to PASS or authorize module/production completion.

## Latest local closure evidence — 2026-12-10

- Fresh `todir_inventory_closure_20261210ac` passed the two focused PostgreSQL
  fixtures **2/2** after the final source change: the independent count timing
  oracle and the valued FIFO/lineage fixture.
- Fresh `todir_inventory_closure_20261210ad` completed **328/328** migration and
  seed scripts, then the complete Inventory project passed **29/29 in 1:08**
  with runtime role `erp_app`. This is the current Inventory baseline after
  source `d4c6b8db3d3e08743756ce1b1e82db40e94ea4f9`.
- The bounded ledger now records T15, T17, T20, T47, IN19, IN22, IN23 and IN24
  as `PASS (bounded)`. These dispositions do not close the broader owner-module,
  period, multi-currency, browser or performance requirements.
- Fresh `todir_quality_acceptance_ae` completed 328/328 seed. Its broad
  Quality/Purchasing class run was not accepted: repeated PostgreSQL
  connection-open timeouts occurred while the test process created per-test
  application factories; the owned run was stopped after the same symptom
  repeated. No financial result was promoted from it.

The individual closure ledger is now [INVENTORY_OPERATIONAL_EXCELLENCE_CLOSURE_LEDGER.md](INVENTORY_OPERATIONAL_EXCELLENCE_CLOSURE_LEDGER.md).
It contains one row for each INV-01–28, T01–T48 and IN00–IN35 requirement,
including the exact oracle, current production evidence, missing action,
disposition and tested source SHA. `NOT RUN`, `PARTIAL` and `OWNER ACCEPTANCE
REQUIRED` rows remain the active execution queue.

This status is bound to implementation source commit `0dd6a8b5ac67b24896b2aed3cd51bb75bbd3c9e7`, started from baseline `942007df1e020795f2ef2346dc2ef5829b459dc2`; the documentation/checksum delivery commit and final pushed SHA are recorded after the final documentation gate. It does not declare `MODULE COMPLETE`, production readiness, or production capacity.

## Verified scope

- Local disposable PostgreSQL databases: `todir_purchasing_vertical_20261208` and its isolated acceptance clone `todir_quality_acceptance_vertical_20261208`, PostgreSQL 18 on host port 15433. The shared 15432 volume was not modified.
- Canonical DbMigrator and Development Seed completed locally on the disposable database. The latest fresh/upgrade verification applied or verified 324 ordered scripts from 29 module manifests, Development Seed version 2026-10-10, runtime role `erp_app` and separate admin role.
- Latest real API + PostgreSQL + Vite + Chromium rerun passed 2/2 on the isolated database after the transfer-retry correction; the desktop and mobile/English journeys were both inspected.
- Arabic desktop, Arabic mobile form, English mobile navigation, real balance summary, real traceability rows, real route subtitles, and no document overflow were inspected.
- Inventory PostgreSQL integration: 17/17 on fresh `todir_inventory_final_20261209b`, including actual Instant/InTransit stock mutation, partial receipt, stable replay/changed-payload rejection, same-warehouse distinct-location validation, atomic two-line Purchasing receipt/replay, and explicit Return operation purpose.
- Purchasing vertical real-stack proof: QA-11 and QA-11b 2/2; Purchasing module tests 10/10; real API Purchasing physical receipt 1/1 and procure-to-receipt workflow 1/1. The new `payload_hash` migration applied and the acceptance clone recorded 8/8 hashed receipt links.
- Sales/POS vertical proof: Sales identity authorization and fulfillment 1/1; cross-owner Sales/Payments/Support recovery 5/5; POS acceptance 16/16 on fresh canonical Development Seed database `todir_pos_full_acceptance_20261208`.
- Quality backend acceptance: 30/30, including the real RabbitMQ Worker Inbox exactly-once case with the local configured RabbitMQ credentials and the new Purchasing recovery/policy cases.
- Ledger: 56/56, including real broker-down/pending then broker-restored/published worker recovery.
- Catalog: 18/18 with local admin/runtime connections.
- FinanceBase: 35/35.
- Architecture: 23/23.
- SeedData: 9/9 with disposable databases and migration lease coverage.
- API, DbMigrator, and Integration Release builds passed; API composition tests (5/5) and Architecture tests (23/23) passed. Frontend typecheck, frontend architecture, localization, API drift, frontend unit suite (321/321), and Frontend Release build passed. The Vite build emitted only existing chunk-size warnings.
- Physical-count controls are implemented and covered by real PostgreSQL: blind reads redact expected/counted/difference, batch entry is bounded and all-or-nothing with row errors, submit/approve separation-of-duties is enforced, posting checks policy/submission/cutoff, and same-day post-snapshot movements are reconciled without mutating the raw difference column.
- Fresh local counting runtime `todir_inventory_counting_20261209b` applied and verified 325 ordered scripts; the 1,000-position count oracle passed 1/1 in approximately 65 seconds. The full Inventory PostgreSQL suite passed 19/19 on the fresh `todir_inventory_full_20261209` runtime.
- Real browser acceptance on the fresh local stack passed 4/4: populated overview/workspaces, real forms with English navigation/mobile layout, committed Instant transfer with persisted `Received` status after refresh, and inline batch count entry with zero quantity persisted after refresh. Fresh Arabic transfer and count screenshots were inspected.
- Transfer creation, shipment and receipt transitions now resolve the persisted source/destination warehouse before authorization: create requires both warehouse scopes, ship requires the source scope, receive requires the destination scope, and physical-count mutations re-resolve the count warehouse before each command. This closes the previously generic entity-only transition guard in the route layer.
- After this authorization correction, a fresh `todir_inventory_scope_20261209` runtime applied/verified 325 scripts and the Inventory PostgreSQL suite passed 19/19. API composition passed 5/5 and Architecture passed 23/23 after the same source change.
- Physical counts now persist an optional location scope. Creation validates that the selected location belongs to the active warehouse and can hold stock, snapshots only that location's balances, and returns the scope name in the session list. Existing warehouse-wide counts remain compatible. The forward-only migration was applied on fresh and seeded PostgreSQL runtimes with RLS restored to `FORCE` before completion.
- Latest clean source verification on `todir_inventory_scan_replay_20261209`: canonical DbMigrator applied/verified 327 ordered scripts, Inventory PostgreSQL passed 21/21 (including session-scan ambiguity, replay/no-double-count, scoped-location, and 1,000-position cases). The same command identity replays without increasing counted quantity; a changed quantity with that identity is rejected. API and InventoryTests Release builds passed with 0 warnings/errors.
- Multi-line transfer document verification on `todir_inventory_transfer_doc_20261209f`: canonical DbMigrator applied/verified 328 ordered scripts and the corrected real PostgreSQL Inventory suite passed 22/22. It includes two durable lines, exact document replay, changed-payload rejection, recoverable document shipping, persisted `Received` custody status, durable scan replay, scoped location behavior and the 1,000-position count case. The earlier Docker interruption during seed is retained as historical recovery evidence, not as the current result.
- Transfer-document detail reads now re-resolve the persisted source and destination warehouses and allow access only when the actor has an applicable read/transfer permission at either authorized warehouse; entity-only permission no longer exposes a document across unrelated branch scopes. API Composition passed 5/5 against `todir_inventory_transfer_doc_20261209f` with `SEED_DEFAULT_PASSWORD` configured.
- Fresh real-stack Chromium proof added for the session scanner: on the canonical seeded UI, a newly created count scans `EG-1-0002`, the first processed HTTP response is deliberately lost after server completion, and the retry returns 200 with exactly one counted line. This confirms durable command replay without double counting; targeted Playwright passed 1/1 after rebuilding the Debug API used by the harness.
- Fresh disposable browser runtime `todir_inventory_browser_20261209h` applied/verified 328 scripts and the complete `inventory-real-stack.spec.ts` passed **5/5** after the final UI/test correction. It covered Arabic populated workspaces, English mobile navigation, committed Instant transfer after refresh, inline count persistence, and lost-response scanner replay. The transfer table no longer renders internal transfer UUIDs; internal IDs remain command identities only.
- The document-owned receipt route now supports destination-side partial receipt without exposing movement identities: a fresh two-line PostgreSQL fixture shipped both lines, received one line in two quantities, then received the second, and reconciled header/line custody to `Received`. The corrected fresh `todir_inventory_transfer_doc_20261209j` run passed **22/22** Inventory tests; API Composition passed **5/5** on the same 328-script runtime. The earlier reused `todir_inventory_transfer_doc_20261209i` 21/22 result was contaminated by its prior mutation and is not acceptance evidence.
- Fresh browser runtime `todir_inventory_browser_20261209k` passed the complete `inventory-real-stack.spec.ts` at **6/6** in 29.9 seconds. The new populated blind-count journey creates a real count on the seeded stock warehouse, opens the real detail dialog, and asserts the Arabic blind-count notice plus absence of book-quantity and difference columns. The run also retained the existing overview, English mobile shell, Instant transfer refresh, inline count persistence, and lost-response scanner replay assertions. A fresh screenshot was captured as `10-count-blind-ar.png`.
- A dedicated Service owner runtime `todir_service_acceptance_20261209m` completed canonical migration/seed at 328 scripts and the existing Service cross-module acceptance passed **2/2** with the required `TODIR_SERVICE_TEST_CONNECTION` guard. The Projects supplier-actual fixture was corrected by provisioning its required Planning budget policy, bucket and successful owner reconciliation before Purchasing admission; focused `PJ15` then passed **1/1** on `todir_inventory_transfer_doc_20261209j`. The Projects Worker fixture also passed **1/1** with the local broker credentials after replacing the stale default password, proving the cost fact, Applied integration evidence, Inbox processing and exact duplicate replay. The earlier combined probe and its setup/authentication failures remain historical evidence only.
- The real API transfer authorization acceptance passed **1/1** on `todir_inventory_transfer_doc_20261209j`: a source-scoped ship actor could not receive, a destination-scoped actor received the shipped line, revocation before a second receipt was enforced, cross-entity access was forbidden, and the document response contained no cost or valuation fields. This closes the backend actor/revocation proof; multi-line browser custody and populated location-scoped browser mutation remain open.
- Fresh real-stack browser runtime `todir_inventory_browser_20261209p` applied/verified 328 scripts and the complete `inventory-real-stack.spec.ts` passed **8/8** in **45.9 seconds** with real API, PostgreSQL, Vite and one Chromium worker. The run proves populated overview, English mobile navigation, Instant transfer persistence, multi-line transfer creation/shipment plus partial receipt, inline count persistence, populated location-scoped count mutation, populated blind-count redaction, and lost-response scanner replay. Screenshots `11-count-location-scoped-ar.png` and `12-transfer-multi-line-partial-ar.png` were inspected.
- The final local backend Inventory regression was rerun on fresh `todir_inventory_test_20261209r` using the separate runtime role `erp_app` (admin used only for migration/seed): `dotnet test backend/Tests/Modules/Inventory/InventoryTests.csproj -c Release --no-restore --logger "console;verbosity=minimal"` — **22/22 passed** in **50 seconds**. The earlier admin-connection-only run failed only at the RLS assertion because PostgreSQL admin bypasses row security; it is not application acceptance evidence.

## Engineering corrections included

- Physical-count snapshots now allocate a distinct line identity per selected balance; the reproduced `count_line_pkey` collision is covered by PostgreSQL integration.
- Inventory read paths no longer expire reservations or write outbox messages. Expiry remains a mutation/worker concern.
- Overview counters use an authoritative server aggregate separate from bounded detail rows.
- Lots, serials, transfers, reservations, and adjustment requests use bounded server-owned list endpoints; catalog identity is enriched through the Catalog capability rather than fabricated in the UI.
- Inventory forms no longer invent product, warehouse, quantity, UOM, source, or currency values. Ambiguous warehouse selection remains explicit.
- Opening, traceability, transfer, reservation, and adjustment surfaces no longer use local demo rows or local-only lifecycle state.
- Traceability details no longer display fabricated purchase references, warehouse distributions, dates, or quantities; unavailable lineage is stated explicitly.
- App-shell session loading ignores stale pre-login responses so a valid login is not overwritten by an earlier 401 response.
- Transfer creation now requires explicit source data, uses Catalog UOMs, preserves dialog-intent identities for retry safety, displays both operational and posting dates, and permits same-warehouse movement only between distinct locations.
- The canonical development seed includes a zero-balance lot record for traceability acceptance without changing the existing stock balance oracle.
- Purchasing receipt commands now carry a canonical payload hash for stable header replay and changed-payload rejection; the migration is forward-only and the baseline schema was left immutable.
- Purchasing-triggered receipt routes now verify Inventory's canonical `inventory.receipt.confirm` permission at every requested warehouse branch or branchless legal-entity scope. Non-valuated stock ignores commercial PO cost when entering Inventory; perpetual valuation still receives the approved source cost/currency for Ledger valuation.
- Transfer receipt retries now preserve the same idempotency key for the same quantity/date payload and rotate it only when the user changes that payload; the posting date is visible and validated against the operational date. Purchasing receipt screens now consume Inventory only through its public frontend boundary.
- Transfer receipt persistence now stores a request hash through a forward-only migration. The real PostgreSQL regression proves exact replay and changed-date rejection for the same idempotency key; the acceptance database contains 1/1 valid persisted transfer receipt hashes.
- Purchasing stale-receipt recovery now carries the original business-intent payload hash while refreshing only the concurrency version. Real PostgreSQL QA-11c proves stale completion recovery, exact original replay, changed-payload rejection, and unchanged Inventory effects.
- Purchasing over-receipt admission now runs under a locked Purchasing policy check before Quality/Inventory effects. A forward-only migration removes only the contradictory received-quantity upper-bound constraint, retains non-negative and cancelled/closed limits, and QA-11d proves Tolerance admission, Tolerance rejection, Approval-required rejection, and zero Inventory operations on rejected requests.
- The restored canonical `inventory-schema.sql` matches the previously applied baseline blob (`2b9cd298`); the known intermediate checksum is normalized only for that exact Inventory script/checksum, while unknown checksum changes remain fail-closed. Fresh install and upgrade runtimes verified the transfer-hash migration and 324-script manifest.
- Receipt admission now holds a tenant/entity/PO-scoped PostgreSQL advisory lock through policy, Quality, Inventory, and Purchasing completion, then rechecks replay under the lock. QA-11e proves two distinct concurrent commands cannot both consume the same outstanding quantity or create orphan Inventory/Quality effects.
- Transfer receipt replay is resolved before status/remaining-quantity rejection, so an exact retry after final receipt is idempotent while a changed payload with the same key remains rejected. The Instant transfer UI completes the backend draft-plus-ship contract in one user confirmation and preserves retry identity.
- The shared Catalog ProductPicker now keeps the selected product visible in the required input, and the shared ComboBox controls its visible input value. This corrected a real browser defect that blocked native form submission after a valid product selection. Transfer status rendering now maps the backend `Received` state to the localized received badge.

## Mandatory work still open

The implementation specification requires independent executable proof for every T01–T48 oracle, every IN00–IN35 requirement, all INV-01–28 dispositions, affected owner-module financial workflows, branch/warehouse transition authorization and revocation, large-count and >500-position behavior, and calibrated performance/user-effort measurements. Those have not all been executed in this closure run. The evidence document records the exact disposition instead of claiming a blanket pass. The Purchasing receipt recovery/policy slice is closed; the broader Inventory mission remains open.

Approved/deferred capabilities remain separate from mandatory work: historical FX, unproven historical origin, durable change tracking, and Service multi-charge billing are governed dependencies/deferrals from the supplied specification. They are not used as waivers for executable Inventory defects. Real browser retry/revocation evidence for scoped actors, blind/scoped count approval, and the complete session-wide barcode journey remains open, as do owner integrations, large-population/performance/user-effort work, and the complete T01–T48/IN00–IN35 matrix. The 8/8 browser run now proves multi-line shipment/partial receipt and location-scoped mutation; it does not claim browser permission revocation or blind approval. The full Inventory mission is still open; no production capacity or module completion is claimed.

## Runtime recovery and cross-owner continuation — 2026-12-10

The administrator restart restored the existing Docker-backed disposable runtime.
WSL 2 reports `docker-desktop` running; Docker `desktop-linux` answers with
client/server **29.2.1**; PostgreSQL 18.6 is ready on port **15433**; and
separate admin/runtime probes passed. Runtime `erp_app` can read owned Inventory
data under tenant context while access to `platform_migration` is denied as
designed. Existing containers, volumes, credentials and RLS were preserved.

Fresh final-source evidence: QA-11 Purchasing/Quality focused acceptance **5/5**
on `todir_quality_acceptance_20261210ah`; Manufacturing P0 owner suite **2/2**
on `todir_mfg_p0_20261210ai`; valued Inventory/Ledger/reversal fixture **1/1**
on `todir_inventory_closure_20261210ai`; and the Ledger closed-period,
next-period reversal and duplicate-concurrency fixture **1/1** on
`todir_mfg_p0_20261210ai`.

These results update T30/T33/IN19/IN25 to truthful partial/bounded evidence;
they do not establish the combined Purchasing valuation contract or an
Inventory-owner cross-period reversal. Browser revocation/recovery, IN33
performance and effort measurements, IN34 drills and the remaining individual
ledger rows remain open. Status remains `NOT_COMPLETE`.

