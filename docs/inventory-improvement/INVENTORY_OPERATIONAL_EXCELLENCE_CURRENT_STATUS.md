# Inventory Operational Excellence — Current Status

Status: `NOT COMPLETE — implementation evidence delivered for the verified bounded scope`

This status is bound to implementation source commit `9e417f1378e896556c28b9c58d5aa2350e6902ba`, started from baseline `7232f5688a14e103cc023b6eb3969eabe80de55a`; the documentation/checksum delivery commit and final pushed SHA are recorded after the final documentation gate. It does not declare `MODULE COMPLETE`, production readiness, or production capacity.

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
- Latest clean source verification on `todir_inventory_scope_location_full_20261209`: canonical DbMigrator applied/verified 326 ordered scripts, Inventory PostgreSQL passed 20/20 (including the scoped-location oracle and the 1,000-position case), API composition passed 5/5, Architecture passed 23/23, migration policy validated 329 SQL files, API drift validated 64 paths, frontend unit tests passed 321/321, frontend typecheck/architecture/localization passed, and the frontend Release build passed with only existing chunk-size warnings.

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

Approved/deferred capabilities remain separate from mandatory work: historical FX, unproven historical origin, durable change tracking, and Service multi-charge billing are governed dependencies/deferrals from the supplied specification. They are not used as waivers for executable Inventory defects. Real browser retry/revocation evidence for scoped actors, transfer multi-line custody, blind/scoped count approval browser journeys, owner integrations, large-population/performance/user-effort work, and the complete T01–T48/IN00–IN35 matrix remain open. The new location-scope backend/UI path has PostgreSQL proof but not yet a dedicated browser mutation proof. The full Inventory mission is still open; no production capacity or module completion is claimed.

