# Inventory Operational Excellence — Execution Checkpoint

## Authorized scope

Implement the supplied Inventory Operational Excellence implementation specification from starting SHA `19b6db52769bb1a392632315ea55eac8fbe1ee1e`, preserve owner-module boundaries, run local PostgreSQL/API/Worker/frontend verification, and maintain truthful evidence. The latest verified implementation source SHA is `9e417f1378e896556c28b9c58d5aa2350e6902ba`; the documentation/checksum delivery commit is reported separately. This checkpoint remains `NOT COMPLETE` until the remaining mandatory oracles are executed.

## Completed and verified

1. Read and retained the study, implementation specification, design-verification report, canonical Inventory Module 13 pack, scoped repository manuals, Product Engineering Principles, and applicable architect skills.
2. Reproduced and corrected the physical-count multi-line primary-key collision.
3. Removed read-side reservation expiry writes and added an aggregate balance summary.
4. Replaced Inventory UI demo data and fabricated traceability values with authoritative bounded API data or explicit unavailable states.
5. Added real-stack Playwright evidence and inspected the Arabic desktop/mobile and English mobile screens.
6. Re-ran the affected owner, architecture, seed, frontend, and runtime gates listed in the evidence report.
7. Corrected same-warehouse transfers so distinct source and destination locations are valid while identical locations remain rejected; the PostgreSQL regression now covers both cases.
8. Removed remaining transfer-form fabrication: warehouses, quantity, UOM, locations, posting date, stable idempotency identity, and source document identity are now explicit or Catalog-derived.
9. Added a canonical zero-balance lot to the development seed so traceability acceptance has an owner-created record without changing the existing stock oracle. Reapplied the seed successfully to `todir_inventory_acceptance_20261208`.
10. Added an atomic multi-line Purchasing receipt path with per-line stable idempotency identities, source-frozen unit cost/currency, all-or-nothing rollback, and replay-safe results; the real PostgreSQL regression also proves a return is persisted with `Return` purpose.
11. Added a bounded cursor-based balance page API ordered by stable balance identity, with no N+1 requery, and covered page continuation in the real PostgreSQL read-path test.
12. Added visible Catalog-owned UOM selection to receive, issue, status-change, and opening forms; blank warehouse/UOM choices remain explicit rather than arbitrary defaults.
13. Began the first vertical Purchasing receipt slice: receipt commands now validate source line/product/UOM identity, outstanding quantity, payload-hash replay, and posting-date order; API receipt routes also revalidate Inventory receipt permission at each distinct warehouse branch or branchless legal-entity scope.
14. Purchasing receipt UI now uses the configured supplier warehouse when available, otherwise requires an explicit authorized warehouse and receiving location; it uses stable command identities across retry and no longer emits fabricated receipt identifiers.
15. The forward-only `payload_hash` migration applied successfully on the isolated PostgreSQL acceptance database; the shared 15432 database was intentionally left untouched because its privileged password was unavailable.
16. The real Purchasing receipt vertical proof passed QA-11/QA-11b 2/2, Purchasing 10/10, real API physical receipt 1/1, and procure-to-receipt workflow 1/1. The acceptance clone contains 8/8 hashed receipt links.
17. At the earlier transfer checkpoint, Architecture 23/23, Inventory 16/16, API Release, and DbMigrator Release were green; that historical Quality result was 28/28. The current post-change Quality acceptance is 30/30 with the local configured RabbitMQ credentials, recorded in items 21–23 below.
18. Sales/POS vertical evidence passed Sales identity/fulfillment 1/1, CrossOwner recovery 5/5, and the complete POS acceptance class 16/16 on a fresh migrated/seeded database. POS acceptance fixtures now use a fractional KG SKU, approved receipt cost/currency, `Return` operation semantics, and an explicit offline signing secret.
19. The transfer receipt UI now preserves retry idempotency for an unchanged payload, rotates identity only after payload edits, exposes both dates, and rejects posting before operational date. Purchasing receipt screens now use Inventory's public frontend contract. Frontend typecheck, architecture, localization, API drift, frontend unit suite 321/321, Vite build, and real browser acceptance 2/2 passed after this change.
20. Transfer receipt replay protection is now persisted server-side via `inventory-forward-fix-transfer-receipt-request-hash.sql`; the fresh `todir_transfer_acceptance_20261208` runtime applied 322 scripts, seeded successfully, and Inventory PostgreSQL tests passed 16/16 including exact replay and changed-date rejection. The database query recorded 1/1 valid receipt hashes.
21. Restored `inventory-schema.sql` to the baseline blob from `2b9cd298`; DbMigrator accepts only the exact known intermediate checksum for that script, normalizes the recorded checksum while preserving migration identity and `applied_at`, and remains fail-closed for unknown changes.
22. Added forward-only Purchasing over-receipt policy migrations. Fresh `todir_inventory_policy_fresh_20261208` and upgraded `todir_transfer_acceptance_20261208` both verified 324 scripts and retained the line invariants. The prior auto-named constraint was removed through the compatibility migration rather than rewriting history.
23. Added QA-11c and QA-11d. Real PostgreSQL execution passed stale recovery/replay/conflict and policy admission/rejection coverage; focused QA-11b/QA-11c/QA-11d plus QA-12 passed, Inventory passed 16/16, Purchasing passed 10/10, and the full Quality acceptance rerun passed 30/30 with local RabbitMQ credentials.
24. Added QA-11e. A real PostgreSQL concurrent receipt fixture with two distinct command identities competing for the same outstanding PO quantity passed 5/5 focused QA-11 cases: one command commits and the other is rejected without duplicate receipt links, Inventory operations, or Receiving inspections.
25. Added a tenant/entity/PO-scoped PostgreSQL advisory admission lock that remains held through policy, Quality, Inventory, and Purchasing completion, with replay rechecked after lock acquisition. This closes the previously unproven admission race for the covered receipt contract.
26. Added the actual Inventory transfer mutation regression. On fresh seeded database `todir_inventory_final_20261209b`, Instant transfer stock is conserved, InTransit dispatch creates custody in transit, partial receipt and final receipt conserve quantity, exact replay is idempotent after completion, and changed payloads are rejected; Inventory passed 17/17.
27. Corrected completed-transfer replay ordering in the Inventory repository and wired Instant transfer UI creation to the existing ship capability so one confirmation performs the full Instant operation while preserving retry safety. Frontend typecheck, architecture, localization, API drift, unit tests, and Release build remain green.
28. Implemented bounded physical-count controls: nullable expected values, inline batch entry (1–100 rows), explicit zero versus uncounted values, durable server-side progress, blind-read redaction, submit/approve separation of duties, policy/cutoff checks, and movement reconciliation based on post-snapshot movement creation time. Fresh PostgreSQL evidence passed the 1,000-position oracle 1/1 and the full Inventory suite 19/19; fresh and upgrade runtimes verified 325 ordered scripts.
29. Corrected the shared ProductPicker/ComboBox selection display and transfer status localization after a real browser failure. The real local API/PostgreSQL/Vite/Chromium run now passes 4/4, including a committed Instant transfer that reloads to `تم الاستلام` and inline count entry that reloads with an explicit `0`. Fresh Arabic transfer and count screenshots were inspected.
30. Corrected route-level warehouse authorization for transfer and physical-count transitions. Creation checks both source and destination warehouses; shipment re-resolves and checks source scope; receipt re-resolves and checks destination scope; count mutations re-resolve the persisted count warehouse before authorization. Fresh `todir_inventory_scope_20261209` migration/seed verified 325 scripts and Inventory PostgreSQL passed 19/19 after this source change; API composition 5/5 and Architecture 23/23 also passed.
31. Added an optional persisted physical-count location scope. The create contract validates an active stock-holding location under the selected warehouse, snapshots only that location, exposes the scope name in the session list, and preserves warehouse-wide behavior when omitted. Fresh `todir_inventory_scope_location_full_20261209` applied/verified 326 scripts; Inventory PostgreSQL passed 20/20, including the scoped-location oracle, with RLS still forced on `physical_count` and `location`.

## Current unfinished items

- Complete independent T01–T48 execution and IN00–IN35 reconciliation.
- Add owner-module fixtures for all supported Sales/POS/Purchasing/Manufacturing/Service/Projects/FixedAssets financial and lineage scenarios.
- Execute branch/warehouse transition authorization, cost-redaction, revocation, and cross-entity API tests.
- Execute large-count, >500-position, bounded batch, performance, and user-effort measurements.
- Perform fresh forward-upgrade and full affected-module regression where not listed as passed in the evidence.
- Extend real-stack browser evidence from the verified committed Instant mutation to retry recovery and permission-revocation scenarios; the current browser run does not prove multi-line custody or revocation.
- Reconcile the new batch/return and bounded-page behavior with the complete owner-module fixture matrix; the current tests are targeted proofs, not completion of all T01–T48/IN00–IN35 requirements.
- Expand the real Purchasing → Quality → Inventory → Ledger receipt oracle to cover partial multi-line receipt, branch revocation, and the full cross-owner financial oracle. Stale Purchasing completion recovery, exact replay/conflict, policy admission, and concurrent admission are now proven; the broader owner-module and operational queue remains open.

## Next executable action

Continue with the next complete vertical workflow: scoped-actor transfer retry/revocation and multi-line custody, then dedicated blind/scoped count approval browser evidence and remaining owner integrations. Do not label the current bounded implementation as module completion until each unresolved row has executable evidence or an exact locked dependency. The current checkpoint remains `NOT COMPLETE`.

