# Inventory Operational Excellence — Execution Checkpoint

## Current continuation — 2026-12-11

Current tested source: `d60f8914f0dd69b298841d9844e9096670a93483`.

Completed in this continuation:

- Corrected Manufacturing Good-output valuation to allocate remaining approved
  WIP across remaining output and to fail closed on over-allocation; removed
  the remaining variance currency fallback to hardcoded EGP.
- Fresh `todir_inventory_owner_20261211c` canonical migration/seed **328/328**;
  T30 **1/1**, T33 **1/1**, and T46/IN33 **1/1** after the final source build.
  T30 persisted output values 15 + 10 = 25 EGP and four Posted facts with
  non-empty balanced journals.
- Fresh `todir_inventory_closure_20261211d` canonical migration/seed
  **328/328** and Inventory **29/29** with `erp_app`; Manufacturing unit
  regression **16/16**.

The next executable actions remain the broader additional-cost/alternate-UOM/
configured-currency/co-product and concurrent-output matrix, calibrated query/
lock and employee-effort measurements, browser revocation/recovery, IN34
incident drills, remaining owner integrations and final affected gates. The
mission remains `NOT_COMPLETE`; IN29 is a non-blocking deferral and IN35 is a
separate human operational gate.

## Current continuation — 2026-12-10

Current tested source: `4c470662cac43fc15de3c8b64a02bdf64900e5bc`.

Completed in this continuation:

- T30 passed **1/1** on fresh `todir_inventory_owner_20261210au` through a
  valued Purchasing order, Planning budget admission, receipt, Manufacturing
  consumption/output and Ledger/Inventory reconciliation.
- T33 passed **1/1** on fresh `todir_inventory_owner_20261210at`, proving
  closed-period rejection and a later-period Inventory reversal with signed
  compensation.
- T46/IN33 bounded workload passed **1/1** on
  `todir_inventory_owner_20261210ap`: 1/20/100/500-line measurements,
  eight hot-product concurrent commands and a real `EXPLAIN ANALYZE BUFFERS`
  plan were captured. The 500-line transaction measured 28.4 seconds and is
  recorded as a conservative local limit, not production capacity.
- IN34's governed Inventory balance rebuild executed on the disposable runtime
  and committed with zero changed rows; the full incident drill matrix remains
  open.

Next executable action: continue the remaining individual ledger rows,
including browser revocation/recovery, T40/T48 concurrent count/read
measurements, the prescribed larger IN33 envelope and user-effort capture,
remaining owner integrations, affected-module regressions and final release
gates. IN29 remains a non-blocking deferred capability and IN35 remains a
separate human acceptance gate. The mission is still `NOT COMPLETE`.

## Authorized scope

Implement the supplied Inventory Operational Excellence implementation specification from starting SHA `19b6db52769bb1a392632315ea55eac8fbe1ee1e`, preserve owner-module boundaries, run local PostgreSQL/API/Worker/frontend verification, and maintain truthful evidence. The latest verified implementation source SHA is `d60f8914f0dd69b298841d9844e9096670a93483`; the documentation/checksum delivery commit is reported separately. This checkpoint remains `NOT COMPLETE` until the remaining mandatory oracles are executed.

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
32. Added a session-scoped physical-count scan command. The backend resolves the code through Catalog/Inventory, locks the count session, matches only persisted lines, rejects zero matches and ambiguous product/location matches, increments the selected line durably, and returns only aggregate progress plus the matched line identity. The frontend now posts directly to the count-session endpoint and refreshes progress/lines, so a scan is no longer limited to the currently loaded page. Fresh `todir_inventory_scan_accept_20261209` applied/verified 326 scripts; the focused ambiguity/session-scope oracle passed 1/1 and the full Inventory suite passed 21/21.
33. Added durable scan command identity and request hashing. `CommandId` is persisted per count session with a payload hash; exact network replay returns the prior line/result without incrementing, while a changed payload with the same identity is rejected. The browser retains the command identity after a failed/lost response so retry is safe, and generates a new identity for a genuinely new physical scan. Fresh `todir_inventory_scan_replay_20261209` applied/verified 327 scripts; the focused replay oracle and full Inventory suite passed.
34. Added an Inventory-owned multi-line transfer document contract. A forward-only migration creates RLS-protected durable document and line identities while retaining existing per-line transfer operations as the custody source of truth. Document creation validates every line, persists stable child identities, supports exact replay and changed-payload rejection, and document shipping is explicitly recoverable line-by-line; existing receipt transitions update document custody status. The focused real PostgreSQL fixture passed 1/1 on `todir_inventory_transfer_doc_20261209b`. Inventory/API Release builds passed with 0 warnings/errors.
35. Isolated the multi-line transfer fixture from shared Development Seed stock by creating its own warehouses and receipt. The focused test still passes 1/1 after the correction. A fresh full-suite rerun was attempted on `todir_inventory_transfer_doc_20261209f`; Docker terminated PostgreSQL during seed (`57P01`) and then the Docker API disappeared. This is an environment interruption, not accepted full-suite evidence.
36. Recovered Docker Desktop by starting the installed local binary and resumed the disposable PostgreSQL container. The fresh `todir_inventory_transfer_doc_20261209f` database completed canonical migration/seed at 328 scripts, and the post-correction Inventory suite passed 22/22, including the new multi-line transfer document test. The earlier interruption is retained as historical recovery evidence; 22/22 is the authoritative current Inventory result.
37. Corrected transfer-document detail authorization: the GET route now resolves both persisted warehouse ends and requires an applicable permission at either end, preserving entity and branch scope and avoiding cost-bearing data expansion. API Composition passed 5/5 against the same local 328-script runtime after the correction.
38. Added a real Chromium regression for scanner lost-response recovery. Against `todir_inventory_transfer_doc_20261209f`, the browser created a fresh count, submitted `EG-1-0002`, lost the first processed response, retried the same retained command identity, and received 200 with `countedLines=1`; targeted Playwright passed 1/1.
39. Corrected the transfer list to remove internal UUIDs from user-facing rows and updated the browser assertion to reconcile the newest persisted row by business state. Fresh `todir_inventory_browser_20261209h` applied/verified 328 scripts; the complete Inventory real-stack Playwright file passed 5/5 after the correction. The earlier contaminated-database 1/5 result is retained as historical fixture contamination evidence, not current acceptance.
40. Added document-owned destination receipt for multi-line InTransit documents. The new line route resolves the persisted destination warehouse before authorization, delegates custody mutation to the existing transfer receipt contract, and returns the document projection. The PostgreSQL fixture now proves ship-two-lines, partial-receive-one-line, complete-that-line, receive-the-second-line, and final header/line `Received` reconciliation. A fresh `todir_inventory_transfer_doc_20261209j` runtime passed Inventory **22/22** and API Composition **5/5**; the reused `...20261209i` 21/22 run is recorded only as contaminated historical evidence.
41. Added real browser proof for populated blind-count presentation. On fresh `todir_inventory_browser_20261209k`, the complete Inventory Playwright file passed **6/6** in 29.9 seconds. The new journey created a real blind count on the seeded stock warehouse, asserted the localized blind notice, and proved expected/difference columns are absent; the run captured `10-count-blind-ar.png`. Frontend typecheck passed after the test change. This closes blind-data presentation proof only; blind approval/posting separation and location-scoped browser mutation remain open.
42. Ran the first bounded remaining-owner probe. A dedicated `todir_service_acceptance_20261209m` canonical runtime passed Service cross-module acceptance **2/2** after the required database guard was configured. The initial combined probe left Projects setup/authentication failures, which were investigated rather than waived.

43. Corrected the PJ15 fixture on source `3b22e57c75accaffcbaa5f31d05a5ad2347c2d62` by creating the required Planning budget policy, bucket and successful owner reconciliation before Purchasing admission. Focused `RealSupplierInvoiceActualReconcilesProjectCommitment` passed **1/1** on `todir_inventory_transfer_doc_20261209j`. The focused PJ45 run initially passed broker authentication with the local provisioned RabbitMQ credentials but exposed an assertion race: the cost fact was committed before the separate integration evidence/Inbox writes became visible. The acceptance test now waits for the authoritative Applied evidence and processed Inbox state, and the rerun passed **1/1** on source `73fbd24718bd486ed72feac35d6cc807bc564a82`.

44. Added and executed `InventoryTransferAuthorizationAcceptanceTests.MultiLineTransferRequiresSourceAndDestinationRolesAndHonorsRevocation` against `todir_inventory_transfer_doc_20261209j`. The real API test passed **1/1** on source `7e6192a4a855b0a8b001fa25fe574c4328ed3e64`: source-only shipment succeeded, source-only receipt was forbidden, destination-only receipt succeeded, destination permission revocation was enforced before a second receipt, cross-entity access was forbidden, and cost/valuation fields were absent from the document response.
45. Added the real multi-line transfer browser workflow: the dedicated modal collects two Catalog-backed lines, explicit source/destination warehouses and dates, creates a durable InTransit document, ships it with the existing capability, and preserves one explicit user confirmation. Fresh `todir_inventory_browser_20261209p` browser evidence passed **8/8**; the journey partially received the newest transfer line and verified the sibling line remained in transit after refresh.
46. Added the populated location-scoped count browser journey. Fresh browser evidence selected `CAIRO-DC - مركز توزيع القاهرة` and `DEFAULT - موقع افتراضي`, created a non-empty session, persisted explicit zero through the batch endpoint, refreshed, and reopened the same scoped session with the zero visible. Screenshot `11-count-location-scoped-ar.png` was inspected.
47. Reran the complete real-stack Inventory browser file on a fresh seeded runtime after the final fixture corrections: **8/8 passed in 45.9 seconds**. Reran the full Inventory PostgreSQL suite on fresh `todir_inventory_test_20261209r` using runtime `erp_app`: **22/22 passed in 50 seconds**. The final frontend gates after the source change were typecheck PASS, architecture/localization PASS, API drift PASS for 64 paths, unit **321/321**, Vite Release build PASS, release gates **73/73**, and migration policy **331 SQL files validated**.

48. Added independent PostgreSQL fixtures for T01, T02 and T04, plus exact valued Inventory/Ledger reconciliation assertions for T47, IN19, IN22 and IN23. On clean `todir_inventory_closure_20261210z`, canonical migration/seed completed **328/328** and the complete Inventory project passed **27/27 in 50 seconds** using `erp_app`. T02 separately passed **1/1** on clean `todir_inventory_closure_20261210y` after adding reservation-through-carton issue coverage.
49. Added the independent T12 quality-hold/release conservation fixture. Clean `todir_inventory_closure_20261210aa` completed **328/328** migration/seed and the current full Inventory project passed **28/28 in 53 seconds** with `erp_app`; T12 records total 100, Available 85 then 90, and QualityHold 15 then 10.

## Current unfinished items

- Complete independent T01–T48 execution and IN00–IN35 reconciliation.
- Add owner-module fixtures for all supported Sales/POS/Purchasing/Manufacturing/Service/Projects/FixedAssets financial and lineage scenarios.
- Execute branch/warehouse transition authorization, cost-redaction, revocation, and cross-entity API tests.
- Execute large-count, >500-position, bounded batch, performance, and user-effort measurements.
- Perform fresh forward-upgrade and full affected-module regression where not listed as passed in the evidence.
- Extend real-stack browser evidence from the verified committed mutations to retry recovery and permission-revocation scenarios; the current browser run does not prove browser-level revocation or blind approval.
- Complete the browser blind-count approval/posting journey and session-wide barcode ambiguity interaction, then continue the remaining owner integrations, performance/user-effort, and T01–T48/IN00–IN35 queue.
- Reconcile the new batch/return and bounded-page behavior with the complete owner-module fixture matrix; the current tests are targeted proofs, not completion of all T01–T48/IN00–IN35 requirements.
- Expand the real Purchasing → Quality → Inventory → Ledger receipt oracle to cover partial multi-line receipt, branch revocation, and the full cross-owner financial oracle. Stale Purchasing completion recovery, exact replay/conflict, policy admission, and concurrent admission are now proven; the broader owner-module and operational queue remains open.

## Next executable action

Execute the blind-count approval/posting browser journey and browser-level revocation/retry cases, then continue the remaining owner integrations, large-population/performance/user-effort measurements, and the complete T01–T48/IN00–IN35 queue. Scanner lost-response recovery, the complete eight-test Inventory browser file, backend transfer actor/revocation 1/1, Service 2/2, Projects PJ15 1/1 and Projects PJ45 1/1 are proven on fresh local runtimes. The fresh runtime-role Inventory suite remains authoritative at 22/22 on `todir_inventory_test_20261209r`. Do not label the current bounded implementation as module completion until each unresolved row has executable evidence or an exact locked dependency. The current checkpoint remains `NOT COMPLETE`.

# Current continuation — 2026-12-10

Source checkpoint: `66f5f455` (full SHA is recorded in the implementation
manifest). This entry is current; the numbered entries below are retained as
historical evidence.

Completed in this continuation:

- Linked every posted physical-count line to the actual adjustment operation
  in `PostPhysicalCountAsync`; PostgreSQL acceptance now asserts the persisted
  lineage rather than only the aggregate status.
- Made transfer conservation independent from mutable Development Seed stock
  by receiving a dedicated fixture quantity before the before-snapshot.
- Added executable browser acceptance for independent blind-count approval and
  actual posting, including creator self-approval rejection, refresh/status
  proof, and the persisted Arabic evidence screenshot.
- Stabilized populated overview/balance assertions with bounded polling rather
  than a timing-sensitive immediate row count.

Fresh evidence:

- `todir_inventory_acceptance_20261210x`: canonical migration/seed; Inventory
  PostgreSQL **22/22** with runtime role `erp_app`.
- `todir_inventory_acceptance_20261210z`: canonical migration/seed and the
  complete real-stack browser file **9/9 in 34.8s**, one worker, local API,
  local PostgreSQL, local Vite preview, and no financial/authentication mocks.
- API Release build: PASS with `DisableApiPortCleanup=true` because the
  already-running governed API owned port 5080. Architecture: **23/23**.
- Sequential frontend TypeScript verification passed with
  `GOMAXPROCS=1` and `NODE_OPTIONS=--max-old-space-size=768` after the current
  E2E changes. Current owner-module regressions also passed: Manufacturing
  **16/16**, FixedAssets **3/3**, Planning **6/6**, Accounting **8/8**,
  Projects **22/22**, and Service **5/5** against the disposable local
  PostgreSQL runtime where a connection guard was required.
- Filtered Inventory costing and closure unit regression passed **10/10**;
  this confirms current costing/period-invariant unit behavior but does not
  close the remaining independent valuation, reconciliation, or scale
  oracles.
- Fresh `todir_inventory_closure_20261210v` migration/seed completed **328/328**
  scripts and the complete Inventory test project passed **24/24** after the
  closure source correction. The current FIFO/Moving Average vectors and
  baseline-relative transfer conservation are included in this run.
- The 1,000-position case additionally paged all balance rows in ten bounded
  pages and verified the final position; targeted acceptance passed **1/1** in
  **44 seconds**.
- Published `docs/runbooks/inventory-operational-recovery.md` with the seven
  required incident procedures and the prohibition on manual SQL stock
  correction; IN34 still needs a disposable drill.

Remaining executable queue (not closed by this checkpoint): reconcile every
INV/T/IN row against its exact oracle; finish remaining owner-module financial
fixtures and browser revocation/recovery journeys; run prescribed large
population, performance and user-effort measurements; and execute the final
affected-module regression/release gates. Current delivery status is
`NOT_COMPLETE`.

The requirement-by-requirement queue is persisted in
`INVENTORY_OPERATIONAL_EXCELLENCE_CLOSURE_LEDGER.md` with 28 INV rows, 48 T
rows and 36 IN rows. The next executable row is the first `NOT RUN` financial
or UOM oracle; no grouped test count may close a row.

## Current continuation — 2026-12-10

Source checkpoint: `d4c6b8db3d3e08743756ce1b1e82db40e94ea4f9` (full SHA is recorded in the implementation
manifest). The fresh `todir_inventory_closure_20261210ac` focused run passed
2/2, and the fresh `todir_inventory_closure_20261210ad` canonical migration /
seed plus complete Inventory suite passed **29/29 in 1:08**. The new exact
count timing and zero-variance fixture closes bounded T17/T20; the same run
adds serial over-issue rejection and original/reversal movement lineage for
bounded T15/IN24, while preserving the bounded T47/IN19/IN22/IN23 evidence.

The next executable action remains the open cross-owner financial fixture
(T30/T33/IN19 expansion), followed by shortage/disposition, browser
revocation/recovery, IN33 workload measurement and the IN34 disposable drill.
The Quality/Purchasing broad rerun on `todir_quality_acceptance_ae` was not
accepted because repeated PostgreSQL connection-open timeouts occurred during
the per-test application-factory sequence; no result from that run was promoted.
Docker recovery is also externally blocked: `com.docker.service` is `Stopped`,
`docker version/ps` hang, TCP port 15433 is reachable but Npgsql cannot open a
session, and `Start-Service -Name com.docker.service` fails with `Cannot open
'com.docker.service' service on computer '.'`. The minimum intervention is an
interactive Administrator start/recovery of Docker Desktop; shared volumes,
credentials and RLS were not changed.
Status remains `NOT_COMPLETE`.

## Resume verification — 2026-12-10

The administrator restart did not restore an executable disposable runtime.
Docker processes are present, but `docker --context desktop-linux info` hangs and
`com.docker.service` is still `Stopped`. Native PostgreSQL 17/18 was inspected
as a safe alternative: Npgsql reached ports 5432/5433 but rejected both
`postgres` and `erp_app` with `28P01` under the previously authorized password;
native `pg_hba.conf` requires `scram-sha-256`. No credential reset, RLS change,
volume change or database mutation was performed. The exact remaining external
intervention is Docker engine recovery or supplying the existing authorized
native disposable-runtime credentials.

## Runtime recovery and financial continuation — 2026-12-10

Source checkpoint: `0dd6a8b5ac67b24896b2aed3cd51bb75bbd3c9e7`.

Docker/WSL/PostgreSQL recovery is complete on the existing disposable runtime:
WSL `docker-desktop` is running, Docker `desktop-linux` responds at client/server
29.2.1, PostgreSQL 18.6 accepts connections on port 15433, separate admin and
`erp_app` authentication passed, Inventory runtime table access passed, and
runtime access to `platform_migration` was denied as designed. Existing
containers and volumes were preserved.

Current executable evidence:

- QA-11 filtered Purchasing/Quality acceptance: **5/5** on fresh
  `todir_quality_acceptance_20261210ah`.
- Manufacturing P0 owner acceptance: **2/2** on fresh
  `todir_mfg_p0_20261210ai`.
- Valued Inventory/Ledger reconciliation and reversal lineage: **1/1** on
  fresh `todir_inventory_closure_20261210ai`.
- Ledger closed-period/next-period reversal and duplicate-concurrency fixture:
  **1/1** on `todir_mfg_p0_20261210ai`.

These results reduce the T30/T33/IN19/IN25 gaps but do not close the combined
Purchasing valuation contract or the Inventory-owner cross-period fixture.
The next executable queue remains the combined owner-source financial fixture,
browser revocation/recovery, IN33 calibrated workloads, IN34 disposable drills,
and final affected regression/release gates. Status remains `NOT_COMPLETE`.

