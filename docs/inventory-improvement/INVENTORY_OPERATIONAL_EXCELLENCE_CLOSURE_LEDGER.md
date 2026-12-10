# Inventory Operational Excellence — Individual Closure Ledger

Status: `NOT_COMPLETE`

This ledger is the execution queue and the authoritative per-requirement
disposition for the current bounded baseline. It replaces grouped summaries;
an adjacent test count never promotes a row to PASS. `PASS (bounded)` means
the exact behavior named in the row has executable evidence, while a broader
requirement still has an explicit gap. `PARTIAL`, `NOT RUN`, and `OWNER
ACCEPTANCE REQUIRED` remain open work. Current implementation assessment SHA:
`d60f8914f0dd69b298841d9844e9096670a93483`. Documentation/push SHA is
reported by the final Git verification because a commit cannot contain its
own hash.

## INV-01–INV-28 findings

| ID | Exact requirement | Implemented behavior / valid evidence | Missing behavior or evidence; executable action | Disposition | Tested source SHA |
|---|---|---|---|---|---|
| INV-01 | Remove runtime fixtures; real scoped lots/serials lists, zero stock before receipt, reload/second-session truth. | Catalog-backed lots/serials and populated traceability are exercised by the real browser run 9/9. | New-lot/no-receipt and second-tenant fixture still need an independent API/browser oracle. | PARTIAL | 62f83216be22c4e02bab505c591792923abbad81 |
| INV-02 | Show actual source lineage or an explicit unavailable state; never fabricate trace. | Fabricated trace fields were removed and unavailable lineage is stated. | Create a real receipt/return/issue chain and assert each detail/history field after reload. | PARTIAL | 62f83216be22c4e02bab505c591792923abbad81 |
| INV-03 | Real transfer list/detail with pending, shipped, partial and received states across refresh/actors. | Instant and multi-line In-Transit shipment/partial receipt/final custody pass on PostgreSQL and browser 9/9. | Browser-level permission revocation and lost response between transitions remain unexecuted. | PARTIAL | 62f83216be22c4e02bab505c591792923abbad81 |
| INV-04 | Read real reservation allocation/source and persist release/cancel results. | Bounded reservation reads and read-path no-write behavior exist. | Owner-linked reservation creation/release/cancel and expiry-worker oracle required. | PARTIAL | 62f83216be22c4e02bab505c591792923abbad81 |
| INV-05 | Server-owned adjustment queue with actual approval/posting and refresh/access truth. | Adjustment and count posting paths are server-owned; blind count approval/posting passed in browser. | Dedicated adjustment queue approval/risk/revocation oracle remains. | PARTIAL | 62f83216be22c4e02bab505c591792923abbad81 |
| INV-06 | Read actual opening operations/evidence; never infer opening from UI state. | Opening is movement-history-backed and no local demo rows remain. | Valued opening import and independent accounting evidence remain. | PARTIAL | 62f83216be22c4e02bab505c591792923abbad81 |
| INV-07 | No fallback identity; require valid variant/effective unit/conversion; test non-seeded tenant and alternate UOM. | Forms use Catalog-owned identity/UOM and blank required choices. | Non-seeded tenant plus alternate-UOM mutation oracle remains. | PARTIAL | 62f83216be22c4e02bab505c591792923abbad81 |
| INV-08 | Use Catalog UOM, entered unit, decimal precision and frozen backend conversion. | Catalog UOM selection and decimal quantities are implemented. | End-to-end frozen-factor receipt/issue/transfer fixture remains. | PARTIAL | 62f83216be22c4e02bab505c591792923abbad81 |
| INV-09 | Manual reservation has real source identity or authorized owner source; never fake lineage. | Constant source identity was removed. | Real source-linked reservation lifecycle is not independently proven. | PARTIAL | 62f83216be22c4e02bab505c591792923abbad81 |
| INV-10 | Resolve valid currency/cost owner; separate cost view/change permission; support non-valuated stock. | SAR/quantity defaults removed; cost fields are not exposed in restricted transfer responses. | Valuated/non-valuated two-currency owner fixture remains. | PARTIAL | 62f83216be22c4e02bab505c591792923abbad81 |
| INV-11 | Stable logical command identity through lost response/retry; changed payload conflicts across cross-module paths. | Transfer and scanner replay are durable; Inventory 22/22 and browser 9/9 prove no duplicate effects. | Complete receipt/issue/adjustment/cross-owner retry matrix remains. | PARTIAL | 62f83216be22c4e02bab505c591792923abbad81 |
| INV-12 | Reproduce multi-position count-line collision; use unique IDs, rollback and 1,000+ positions. | Unique count-line IDs, rollback and 1,000-position count are proven; posted operation lineage is now persisted and asserted. | No material gap for the implemented count identity path; broader count matrix remains under INV-21/22. | PASS (bounded) | 62f83216be22c4e02bab505c591792923abbad81 |
| INV-13 | Validate distinct warehouses/locations and reject identical resolved position. | Same-warehouse distinct locations pass; identical position rejection is in PostgreSQL 22/22. | None for the stated invariant. | PASS (bounded) | 62f83216be22c4e02bab505c591792923abbad81 |
| INV-14 | Resolve actual source/destination scope and reauthorize every read/write transition. | Real API source-only ship, destination-only receipt, revocation, cross-entity denial and cost redaction pass. | Browser-level revocation/reload journey and all list/detail routes remain. | PARTIAL | 62f83216be22c4e02bab505c591792923abbad81 |
| INV-15 | Separate complete server aggregates from paged details; critical item after first page must not be omitted. | Server aggregate and bounded cursor page exist. | Fresh >500 critical-after-page oracle is not recorded in the current continuation. | PARTIAL | 62f83216be22c4e02bab505c591792923abbad81 |
| INV-16 | Reads do not mutate/expire reservations; worker expiry is deterministic and exactly once. | Read-side expiry/outbox writes were removed and regression exists. | Worker expiry/release exact-once and lag semantics require a fresh oracle. | PARTIAL | 62f83216be22c4e02bab505c591792923abbad81 |
| INV-17 | Bounded batched owner read with full aggregate, cursor/coverage and no N+1. | Bounded balance/line pages and server aggregates exist. | Multi-variant owner population and query-plan/no-N+1 measurement remain. | PARTIAL | 62f83216be22c4e02bab505c591792923abbad81 |
| INV-18 | POS/Sales UOM conversion and source identity are correct; preserve unknown historical origin. | POS suite and Sales/POS source contracts are retained. | Exact 1 carton=12 base-unit reserve/issue/return oracle is not current evidence. | PARTIAL | 62f83216be22c4e02bab505c591792923abbad81 |
| INV-19 | Valued receiving/production output uses owner cost/currency and immutable Ledger valuation. | Fresh T30 integrated PostgreSQL fixture proves valued Purchasing receipt, Manufacturing material cost, partial Good output allocation 15+10=25 EGP, four Posted Inventory facts and non-empty balanced journals. | Multi-currency, alternate-UOM and co/by-product owner matrix remains. | PASS (bounded) | d60f8914f0dd69b298841d9844e9096670a93483 |
| INV-20 | Return movement keeps return purpose/source/cost/original operation and is not credit-only stock. | Explicit `Return` operation purpose is persisted. | Full correction/return lineage and cross-period financial oracle remains. | PARTIAL | 62f83216be22c4e02bab505c591792923abbad81 |
| INV-21 | Count approval/cutoff/concurrency rules cannot be bypassed by posting endpoint. | Blind approval, self-approval denial and posting policy checks pass in browser/PostgreSQL. | Routine-vs-exception policy, cutoff and movement-race matrix remains. | PARTIAL | 62f83216be22c4e02bab505c591792923abbad81 |
| INV-22 | Inline keyboard/scanner count, scoped population, blind mode, progress, batch validation and large counts. | Inline batch entry, scanner replay, scoped/blind counting and 1,000 positions pass. | Ambiguous identity interaction across the complete session and effort measurements remain. | PARTIAL | 62f83216be22c4e02bab505c591792923abbad81 |
| INV-23 | Authorized expiry/quarantine/disposition path exists while ordinary pick remains blocked. | Expiry guard is preserved for ordinary paths. | Authorized scrap/quarantine disposition oracle is not executed. | PARTIAL | 62f83216be22c4e02bab505c591792923abbad81 |
| INV-24 | Mixed currencies fail closed or remain grouped; valuation reconciles with aligned date/currency. | Mixed-currency aggregation fail-closed behavior exists. | Full Ledger/valuation/date reconciliation is not current evidence. | PARTIAL | 62f83216be22c4e02bab505c591792923abbad81 |
| INV-25 | Promised delivery date is owner-sourced; unknown remains unknown. | No fabricated date is added. | Actual Purchasing promised-date fixture is required. | PARTIAL | 62f83216be22c4e02bab505c591792923abbad81 |
| INV-26 | Resolve trusted workspace/default assignment; ambiguous choices are explicit; no fake source/default quantity/UOM/currency. | Forms are source-driven, blank when ambiguous, and use Catalog UOMs; browser forms are real. | Business timezone/posting policy across every form needs a complete journey matrix. | PARTIAL | 62f83216be22c4e02bab505c591792923abbad81 |
| INV-27 | Preserve slice tests and add unmocked real-stack owner-document lifecycle tests. | Real API/PostgreSQL/Vite/Chromium 9/9 exists with no financial/auth mocks. | Full owner-document lifecycle coverage beyond Inventory remains. | PARTIAL | 62f83216be22c4e02bab505c591792923abbad81 |
| INV-28 | Unknown authorization fails closed; no cost/source disclosure or stale cross-context cache. | API scope/revocation/cost-redaction and English/Arabic browser boundaries are proven. | Full read/list/export/revocation browser matrix remains. | PARTIAL | 62f83216be22c4e02bab505c591792923abbad81 |

## T01–T48 acceptance oracles

| ID | Exact oracle | Current evidence | Required executable action / gap | Disposition | Tested source SHA |
|---|---|---|---|---|---|
| T01 | Receipt 100, issue 30, reserve 20 → on-hand 70, reserved 20, free 50; release → free 70. | `ReceiptIssueReserveAndReleaseMatchExactAvailabilityOracle` passed on clean PostgreSQL: 70/20/50, then 70/0/70. | No gap for the stated quantity/reservation oracle; broader owner-source reservation lifecycle remains open. | PASS (bounded) | d4c6b8db3d3e08743756ce1b1e82db40e94ea4f9 |
| T02 | Carton 12 base units; reserve/issue/return use exactly 12, with frozen factor. | `ProductUomFactorTwelveIsFrozenAcrossCartonReceiptIssueAndReturn` passed on clean PostgreSQL: factor 12, reservation 12 base units, carton issue/return 12 base units, and all three history rows snapshot factor 12. | No gap for the stated conversion oracle; broader POS/Sales owner matrix remains open. | PASS (bounded) | d4c6b8db3d3e08743756ce1b1e82db40e94ea4f9 |
| T03 | Exact lost-response replay is same operation; changed payload conflicts. | Transfer/scanner replay pass; receipt/issue matrix absent. | Run receipt, issue, transfer, count and owner retry fixture. | PARTIAL | 62f83216be22c4e02bab505c591792923abbad81 |
| T04 | Concurrent issues 8 from free 10 permit exactly one completion. | `ConcurrentIssuesOfEightFromFreeTenCommitExactlyOnce` passed on clean PostgreSQL: one command committed, one rejected, final on-hand/free 2/2. | No gap for the stated Inventory issue race; broader cross-owner concurrency remains open. | PASS (bounded) | d4c6b8db3d3e08743756ce1b1e82db40e94ea4f9 |
| T05 | FIFO 10@5 + 10@7; issue 12 → cost 64, carry 56. | `InventoryCostingTests.FifoAcceptanceVectorUsesApprovedBusinessValues` asserts cost 64, quantity 8, carrying value 56; fresh PostgreSQL FIFO fixture also asserts the corresponding 960 carrying-value result for 100/120 layers. | Ledger fact/control reconciliation remains open. | PASS (bounded) | 62f83216be22c4e02bab505c591792923abbad81 |
| T06 | Moving average 10@5 + 10@7; issue 12 → value 72, carry 48. | `InventoryCostingTests.MovingAverageAcceptanceVectorUsesApprovedBusinessValues` asserts value 72, quantity 8, carrying value 48 and average 6. | Valued owner/Ledger reconciliation remains open. | PASS (bounded) | 62f83216be22c4e02bab505c591792923abbad81 |
| T07 | Non-valuated quantity has no fabricated zero financial value; service is non-stock. | Non-valuated paths exist; no exact independent fixture. | Prove API/Ledger absence with two products. | PARTIAL | 62f83216be22c4e02bab505c591792923abbad81 |
| T08 | Instant transfer 10 A→B; entity total unchanged and no consumption/duplicate valuation. | Fresh PostgreSQL transfer conservation and browser instant transfer pass. | None for covered path. | PASS (bounded) | 62f83216be22c4e02bab505c591792923abbad81 |
| T09 | Same warehouse, distinct locations allowed; identical resolved position rejected. | PostgreSQL 22/22. | None for stated oracle. | PASS (bounded) | 62f83216be22c4e02bab505c591792923abbad81 |
| T10 | Ship 10, receive 6 then 4; transit/destination quantities and replay exact. | Multi-line/partial/final receipt PostgreSQL and browser pass. | None for covered document path. | PASS (bounded) | 62f83216be22c4e02bab505c591792923abbad81 |
| T11 | Destination shortage/damage retains real outstanding custody or approved disposition. | No shortage/damage disposition fixture. | Execute partial shortage/damage fixture. | NOT RUN | 62f83216be22c4e02bab505c591792923abbad81 |
| T12 | Quality hold 15/100 then release 5 preserves total and changes free 85→90. | `QualityHoldAndReleasePreserveTotalAndAdjustFreeQuantity` passed on clean PostgreSQL: total 100, Available 85/90, QualityHold 15/10. | No gap for the stated status conservation oracle; authorized disposition and owner quality matrices remain open. | PASS (bounded) | d4c6b8db3d3e08743756ce1b1e82db40e94ea4f9 |
| T13 | Expired lot normal pick denied; authorized scrap changes quantity with evidence. | Normal expiry guard retained. | Execute authorized disposition fixture. | PARTIAL | 62f83216be22c4e02bab505c591792923abbad81 |
| T14 | Lot/serial without receipt has zero on-hand and truthful identity/dates. | Real traceability read path; no create/no-receipt oracle. | Execute create/reload/second-session fixture. | PARTIAL | 62f83216be22c4e02bab505c591792923abbad81 |
| T15 | Serial receives/dispatches once; duplicate/over-quantity rejected; history complete. | The fresh PostgreSQL closure run exercised serial receipt/reservation/issue, duplicate-serial create rejection under race, and a second issue of the consumed serial was rejected. | A broader owner-document serial matrix remains open. | PASS (bounded) | d4c6b8db3d3e08743756ce1b1e82db40e94ea4f9 |
| T16 | Two-plus-position count has unique IDs and complete snapshot. | PostgreSQL 22/22 plus 1,000-position case. | None for stated identity oracle. | PASS (bounded) | 62f83216be22c4e02bab505c591792923abbad81 |
| T17 | Snapshot 20, issue 3, count 16 → expected 17, variance -1; later movement preserved. | `PhysicalCountReconcilesPostSnapshotMovementAndZeroVarianceWithoutExtraMovement` passed on fresh PostgreSQL: snapshot expected 20, issue 3, entered 16, posted variance -1, final on-hand 16; the later movement is included in the reconciliation. | Broader concurrent movement/lock measurement remains open under T40. | PASS (bounded) | d4c6b8db3d3e08743756ce1b1e82db40e94ea4f9 |
| T18 | Blind user never receives expected/count/difference, including API/cache. | Browser redaction and backend blind-data protection pass. | None for covered blind-read boundary. | PASS (bounded) | 62f83216be22c4e02bab505c591792923abbad81 |
| T19 | Above-policy count requires independent review; no self-approval or bypass. | Browser 9/9 proves self-denial, independent approval and posting. | Execute configurable threshold variants. | PASS (bounded) | 62f83216be22c4e02bab505c591792923abbad81 |
| T20 | Routine authorized zero-variance count posts no adjustment and completes audit. | The same fresh fixture entered 16 against expected 16, posted variance 0, preserved movement-history count, and retained on-hand 16. | Broader policy-threshold variants remain open under T21. | PASS (bounded) | d4c6b8db3d3e08743756ce1b1e82db40e94ea4f9 |
| T21 | Approval/posting race revalidates actor/scope/version/policy/period; one posting. | Policy and version checks exist; no exact race oracle. | Concurrent approval/post fixture. | PARTIAL | 62f83216be22c4e02bab505c591792923abbad81 |
| T22 | Reservation read does not write; expiry worker exactly once and free stock is consistent. | Fresh PostgreSQL `ReadPathsDoNotExpireReservationsOrWriteOutbox` proves read-side counts/outbox are unchanged; the same suite expires a reservation concurrently twice, asserts one `Expired` event and free stock 3/0. | Worker process restart/broker recovery remains open. | PASS (bounded) | 62f83216be22c4e02bab505c591792923abbad81 |
| T23 | >500 balances aggregate completely; critical item after first page is not omitted. | Fresh PostgreSQL `PhysicalCountHandlesThousandPositionsAndMovementReconciliation` now pages 1,000 balance positions in batches of 100 and asserts all 1,000 rows plus the final location. | Query-plan/latency and larger-than-1,000 scale remain open. | PASS (bounded) | 62f83216be22c4e02bab505c591792923abbad81 |
| T24 | Warehouse/branch scope controls reads, ship and receive. | Real API authorization/revocation 1/1; browser not complete. | Browser source/destination actor journey. | PARTIAL | 62f83216be22c4e02bab505c591792923abbad81 |
| T25 | Cost-restricted user performs physical task without cost in API/UI/history/export. | API document cost redaction and authorization pass. | History/export and browser cost boundary. | PARTIAL | 62f83216be22c4e02bab505c591792923abbad81 |
| T26 | Cross-tenant/entity IDs and revoked access fail closed with no leakage. | Real API cross-entity/revocation pass. | Browser and all read/detail routes. | PARTIAL | 62f83216be22c4e02bab505c591792923abbad81 |
| T27 | Partial sales fulfillment/return changes actual issue/return only; credit-only return no stock. | Sales/POS bounded suites pass. | Exact partial fulfillment/return independent fixture. | PARTIAL | 62f83216be22c4e02bab505c591792923abbad81 |
| T28 | POS cash/card/anonymous/named/offline recovery moves stock once and retains latency gate. | POS 16/16 historical accepted. | Rebind exact oracle to current SHA/runtime. | PARTIAL | 62f83216be22c4e02bab505c591792923abbad81 |
| T29 | PO partial receipt/return/quality hold; owner remaining qty and financial credit are correct. | Purchasing recovery/policy slices pass. | Full partial/return/quality/financial fixture. | PARTIAL | 62f83216be22c4e02bab505c591792923abbad81 |
| T30 | Valued PO receipt and manufacturing output reconcile immutable cost/currency/Ledger. | Fresh `todir_inventory_owner_20261211c` passed **1/1** after the valuation correction: PO receipt 25 EGP, material issue 25 EGP, Good outputs 6+4 with final values 15+10=25 EGP, four Posted Inventory facts and four non-empty balanced two-line journals. | Alternate UOM, configured non-EGP base, additional-cost, co/by-product and concurrent/lost-response matrix remains. | PASS (bounded) | d60f8914f0dd69b298841d9844e9096670a93483 |
| T31 | Production issue/return/output and service parts preserve source/UOM/cost and no duplicate completion. | Service 2/2 and focused Projects evidence. | Manufacturing plus complete service parts fixture. | PARTIAL | 62f83216be22c4e02bab505c591792923abbad81 |
| T32 | Project consumption/reversal and asset candidate have one actual owner event. | Projects focused cases pass. | FixedAssets and exact reversal/asset fixture. | PARTIAL | 62f83216be22c4e02bab505c591792923abbad81 |
| T33 | Cross-period reversal retains original and posts signed compensating entries. | Fresh `todir_inventory_owner_20261211c` T33 fixture passed **1/1** after the final source build: closed-period reversal rejected, later Ledger period opened through owner API, cross-period reversal committed with signed movement/value compensation and zero Ledger imbalance. | Broader multi-currency and owner matrix remains open; the exact bounded fixture is closed. | PASS (bounded) | d60f8914f0dd69b298841d9844e9096670a93483 |
| T34 | Mixed units/currencies are not meaninglessly summed; known/unknown stay separate. | Mixed-currency fail-closed path exists. | Independent mixed unit/currency report fixture. | PARTIAL | 62f83216be22c4e02bab505c591792923abbad81 |
| T35 | API failure differs from truly empty; retry is available and no demo data appears. | Real empty/rows browser paths exist. | Inject controlled read failure and assert state-specific UI. | NOT RUN | 62f83216be22c4e02bab505c591792923abbad81 |
| T36 | Reload/second user/restart reflects server truth. | Browser refresh and independent approver pass. | Add process-restart/second-actor verification across transfer/count. | PARTIAL | 62f83216be22c4e02bab505c591792923abbad81 |
| T37 | Simple warehouse and complex locations expose only necessary fields with same invariants. | Warehouse/location modes and scoped count UI exist. | Real comparative effort/field necessity oracle. | PARTIAL | 62f83216be22c4e02bab505c591792923abbad81 |
| T38 | 20-line receipt/issue/transfer avoids repeated source data and has stable intent/recovery. | Multi-line transfer browser proof; no 20-line mixed operation. | 20-line receipt/issue/transfer workload. | PARTIAL | 62f83216be22c4e02bab505c591792923abbad81 |
| T39 | Middle-line batch failure/broker redelivery has correct boundaries and no double stock/Ledger. | Broker/worker suites exist; no exact middle-line Inventory oracle. | Execute failure/redelivery fixture and reconcile effects. | PARTIAL | 62f83216be22c4e02bab505c591792923abbad81 |
| T40 | 1,000+ count with simultaneous movement has complete progress/no lost updates and measured locks. | 1,000-position count pass; no simultaneous movement/lock measurement. | Concurrent count movement workload. | PARTIAL | 62f83216be22c4e02bab505c591792923abbad81 |
| T41 | Fresh migration and forward upgrade preserve invariants, seed, checksums, RLS and no reset. | Fresh/upgrade migration evidence and checksum gates pass. | Rebind final migration evidence to current SHA. | PASS (bounded) | 62f83216be22c4e02bab505c591792923abbad81 |
| T42 | Sales 2,200 EGP and Collections 622,815/30,550/592,265 EGP remain exact. | Accepted historical baselines are preserved. | Final local re-run against current final baseline. | PARTIAL | 62f83216be22c4e02bab505c591792923abbad81 |
| T43 | Downstream contracts pass; disabled optional module has graceful absence and no route. | Architecture/API drift and owner suites pass historically. | Current full affected consumer/release run. | PARTIAL | 62f83216be22c4e02bab505c591792923abbad81 |
| T44 | Arabic/English desktop/mobile, scanner/keyboard, market wording, focus and result states work. | Arabic/English screenshots and 9/9 browser flow pass. | Complete keyboard/ambiguous/error/focus matrix. | PARTIAL | 62f83216be22c4e02bab505c591792923abbad81 |
| T45 | Interrupted session/lost connection has durable state/retry without false success. | Lost-response scanner replay passes; transfer retry backend exists. | Browser transfer permission/lost-response recovery. | PARTIAL | 62f83216be22c4e02bab505c591792923abbad81 |
| T46 | Measure inputs/clicks/re-entry/confirmations/time for 1/20/100 lines; no repeated known fields/approvals. | Backend bounded workload passed **1/1** on `todir_inventory_owner_20261211c` after the final source build: 1/20/100/500-line timings, eight hot-product concurrent commands and an EXPLAIN plan were recorded. | Real employee click/re-entry/confirmation capture, query/lock sampling and calibrated repeated p50/p95/p99 samples remain. | PARTIAL | d60f8914f0dd69b298841d9844e9096670a93483 |
| T47 | Signed movement sum equals balances and valued entries reconcile to control balance/date/currency. | Final-source fresh `todir_inventory_closure_20261210ai` run of `ReceiptReplayIssueAndBalanceUseRealPostgresAndCatalogConversions` passed **1/1** and asserted `Reconciled`, EGP, zero difference, InventoryValue=LedgerValue, signed valued history net quantity 1, and original/reversal lineage. | Scale, period-lock and cross-owner valuation matrices remain open. | PASS (bounded) | 0dd6a8b5ac67b24896b2aed3cd51bb75bbd3c9e7 |
| T48 | Concurrent operational/analytical reads use read-only snapshot, no expiry writes/blocking and bounded coverage. | Read-side no-write regression passes. | Concurrent workload and latency/lock measurement. | PARTIAL | 62f83216be22c4e02bab505c591792923abbad81 |

## IN00–IN35 canonical exit gates

| ID | Exact requirement | Current evidence | Missing behavior/evidence; executable action | Disposition | Tested source SHA |
|---|---|---|---|---|---|
| IN00 | ADRs approve ownership, optional architecture, Default Location, Movement/Balance, Reservation/On Hand, costing, valuation boundary and permanent history. | Canonical Module Pack and architecture decisions are present. | Reconcile ledger to each ADR and record no contradiction. | PASS (documented) | 62f83216be22c4e02bab505c591792923abbad81 |
| IN01 | business_inventory schema, FORCE RLS, tenant/entity-safe FKs, exact decimals, UUIDv7 and isolated tests. | Fresh migrations, RLS tests and architecture gates pass. | Final current-SHA migration/checksum rebind. | PASS (bounded) | 62f83216be22c4e02bab505c591792923abbad81 |
| IN02 | Activation supports simple Main Warehouse without configuring locations. | Seed/runtime supports Main Warehouse. | Explicit activation acceptance not separately rerun. | PARTIAL | 62f83216be22c4e02bab505c591792923abbad81 |
| IN03 | WarehouseOnly, Locations and HierarchicalLocations work concurrently in one tenant. | Location-scoped count and warehouse-only paths exist. | One-tenant three-mode fixture. | NOT RUN | 62f83216be22c4e02bab505c591792923abbad81 |
| IN04 | Product profile controls stocked/non-stocked, quantity/lot/serial, valuation/costing and negative-stock policy. | Profiles and policy controls exist; Inventory suite passes. | Cross-profile owner fixture. | PARTIAL | 62f83216be22c4e02bab505c591792923abbad81 |
| IN05 | Every confirmed quantity change creates immutable movement; no external direct write. | Inventory movement contract and conservation tests pass. | Cross-owner immutable write-denial oracle. | PARTIAL | 62f83216be22c4e02bab505c591792923abbad81 |
| IN06 | Current balance is strongly consistent and rebuildable. | Balance projection and movement tests pass. | Projection rebuild/mismatch runbook and oracle. | PARTIAL | 62f83216be22c4e02bab505c591792923abbad81 |
| IN07 | Base UOM normalization plus entered UOM/factor snapshot. | Catalog UOM path is wired. | Exact factor snapshot fixture. | PARTIAL | 62f83216be22c4e02bab505c591792923abbad81 |
| IN08 | Simple and advanced receipt workflows use the same movement truth. | Purchasing receipt vertical is bounded and Inventory receipt is transactional. | Complete simple/advanced cross-owner reconciliation. | PARTIAL | 62f83216be22c4e02bab505c591792923abbad81 |
| IN09 | Issue supports delivery, internal use, authorized manual issue, returns/scrap without Sales/Invoicing owning stock. | Issue/return contracts exist. | Full source-purpose fixture and scrap path. | PARTIAL | 62f83216be22c4e02bab505c591792923abbad81 |
| IN10 | Instant and In-Transit transfers preserve quantity and exact history. | PostgreSQL/browser multi-line transfer and partial receipt pass. | Browser revocation/recovery remains. | PARTIAL | 62f83216be22c4e02bab505c591792923abbad81 |
| IN11 | Optional reservations prevent accidental over-reservation under concurrency. | Fresh PostgreSQL reservation race admits one of two competing reservations, leaves on-hand 1 and reserved 1; expiry/read no-write cases are also executed. | Process-restart/recovery and complete owner-source reservation lifecycle remain open. | PASS (bounded) | 62f83216be22c4e02bab505c591792923abbad81 |
| IN12 | Product/warehouse/location/lot/serial/document/as-of history is queryable. | Traceability and movement-backed views exist. | Full cross-key history fixture. | PARTIAL | 62f83216be22c4e02bab505c591792923abbad81 |
| IN13 | Lot quantities, expiry and traceability are exact. | Lots/traceability rows are real and expiry guards remain. | Lot mutation/expiry disposition oracle. | PARTIAL | 62f83216be22c4e02bab505c591792923abbad81 |
| IN14 | One serial cannot exist/issue twice; lifecycle is queryable. | Serial support exists. | Exact duplicate serial/lifecycle fixture. | NOT RUN | 62f83216be22c4e02bab505c591792923abbad81 |
| IN15 | Available/Hold/Damaged statuses preserve On Hand without a separate truth. | Status/movement paths exist. | Exact hold/release/damaged reconciliation. | PARTIAL | 62f83216be22c4e02bab505c591792923abbad81 |
| IN16 | Physical count supports simple, scoped and live operation without global freeze. | Inline, scoped, blind and 1,000-position browser proof. | Live simultaneous movement oracle. | PARTIAL | 62f83216be22c4e02bab505c591792923abbad81 |
| IN17 | Adjustments always leave movement/reason/approval history. | Count posted-line operation lineage is now persisted/asserted. | General adjustment queue and audit fixture. | PARTIAL | 62f83216be22c4e02bab505c591792923abbad81 |
| IN18 | Opening quantity/value and traceability imports are idempotent. | Opening read path exists. | Actual import/idempotency fixture. | NOT RUN | 62f83216be22c4e02bab505c591792923abbad81 |
| IN19 | Valuation entries separate quantity and value truth. | Fresh `todir_inventory_owner_20261211c` T30 passed **1/1** after the final source build and proved quantity/value separation, remaining-cost Good output allocation 15+10=25 EGP, four Posted facts and non-empty balanced journals. | Broader multi-currency, alternate-UOM and co/by-product owner matrix remains open. | PASS (bounded) | d60f8914f0dd69b298841d9844e9096670a93483 |
| IN20 | Moving Average golden vectors/property tests pass at scale. | Exact approved 10@5 + 10@7 → issue 12 vector passes with 72 consumption, 48 carrying value and average 6. | Property/scale workload and Ledger reconciliation remain open. | PASS (bounded) | 62f83216be22c4e02bab505c591792923abbad81 |
| IN21 | FIFO golden vectors/property tests pass at scale. | Exact approved 10@5 + 10@7 → issue 12 vector passes with 64 consumption, 56 carrying value and 8 units in the 7-cost layer. | Property/scale workload and Ledger reconciliation remain open. | PASS (bounded) | 62f83216be22c4e02bab505c591792923abbad81 |
| IN22 | Inventory emits semantic Facts; Ledger creates Journal Entries. | Final-source fresh Inventory fixture passed **1/1** and asserted `InventoryReceiptValued`/`InventoryIssueValued` facts, matching Ledger roles and outbox evidence. | Owner output/receipt matrix remains open. | PASS (bounded) | 0dd6a8b5ac67b24896b2aed3cd51bb75bbd3c9e7 |
| IN23 | Carrying value reconciles to GL control balance. | Final-source fresh Inventory fixture passed **1/1** with `Reconciled`, EGP, equal InventoryValue/LedgerValue and Difference 0. | Period and multi-currency reconciliation matrix remains open. | PASS (bounded) | 0dd6a8b5ac67b24896b2aed3cd51bb75bbd3c9e7 |
| IN24 | Cost correction/revaluation never rewrites original Movement. | Final-source fresh Inventory fixture passed **1/1** and proved the original `Receipt` remained beside a separate `Reversal`, with the Ledger reversal fact present. | Broader revaluation and period matrix remains open. | PASS (bounded) | 0dd6a8b5ac67b24896b2aed3cd51bb75bbd3c9e7 |
| IN25 | Backdating/period locks are deterministic and controlled. | Fresh Ledger fixture passed **1/1** on `todir_mfg_p0_20261210ai`: closed original period reversal was rejected, a valid next-period reversal succeeded, and duplicate concurrency was serialized. | Inventory-owner backdating/reversal fixture and final cross-owner binding remain open. | PARTIAL | 0dd6a8b5ac67b24896b2aed3cd51bb75bbd3c9e7 |
| IN26 | Optional Putaway disabled mode adds no burden. | No new mandatory putaway workflow added. | Toggle-off acceptance fixture. | PARTIAL | 62f83216be22c4e02bab505c591792923abbad81 |
| IN27 | Optional Picking disabled mode gives clear source instructions when enabled. | No complete picking workflow evidence. | Enabled/disabled picking fixture. | NOT RUN | 62f83216be22c4e02bab505c591792923abbad81 |
| IN28 | Product/location/lot/serial scan flows are validated. | Scanner replay and session-wide resolution paths are implemented. | Ambiguous lot/location/serial browser interaction. | PARTIAL | 62f83216be22c4e02bab505c591792923abbad81 |
| IN29 | Replenishment suggestions do not mutate stock until confirmed. | No new replenishment engine is in scope; normal receipt, issue, transfer, putaway and picking paths remain supported without implicit stock mutation. Existing suggestion reads are non-mutating. | Formal capability deferral record is separate; this is not a blocker to unrelated Inventory engineering. | OWNER DECISION REQUIRED (deferred capability; non-blocking) | 62f83216be22c4e02bab505c591792923abbad81 |
| IN30 | Sales/Purchasing/Invoicing/POS integrate through contracts only. | Architecture/API drift and selected owner suites pass. | Complete cross-owner financial/lineage fixture. | PARTIAL | 62f83216be22c4e02bab505c591792923abbad81 |
| IN31 | Reports are paginated/indexed and have no N+1. | Bounded pages and aggregates exist. | Query-plan and larger population measurement. | PARTIAL | 62f83216be22c4e02bab505c591792923abbad81 |
| IN32 | Warehouse/cost/adjustment/count permissions and audit pass. | API authorization, revocation, cost redaction, blind approval pass. | Complete route/export/audit matrix. | PARTIAL | 62f83216be22c4e02bab505c591792923abbad81 |
| IN33 | Benchmarks include millions, hot SKU, 500-line, reservation/serial races, large count, rebuild, broker outage and Ledger rollback. | Bounded local T46/IN33 run passed **1/1** on `todir_inventory_owner_20261211c` after the final source build: 1/20/100/500-line workload, eight hot-product commits and real `EXPLAIN (ANALYZE, BUFFERS)` evidence. | Million-scale, broker-outage/Ledger-rollback, query/lock sampling, repeated p50/p95/p99 and complete count/population matrix remain; no production capacity is claimed. | PARTIAL | d60f8914f0dd69b298841d9844e9096670a93483 |
| IN34 | Runbooks cover projection/value mismatch, stuck transfer, opening failure, recalculation, rebuild and RLS incident; no manual SQL stock correction. | Published [inventory operational recovery runbook](../runbooks/inventory-operational-recovery.md) covers all seven incidents; the governed `--rebuild-inventory-balances` command completed on disposable `todir_inventory_owner_20261210ap` with changed rows 0. | Complete the remaining disposable incident drills and bind before/after evidence. | PARTIAL | 4c470662cac43fc15de3c8b64a02bdf64900e5bc |
| IN35 | Product Architect, Warehouse Lead, Senior Accountant, Backend/Frontend Leads, Performance Engineer and QA/Security sign off before pilot. | Human operational approval is intentionally not fabricated. | Obtain explicit human signoff after technical gates. | OWNER ACCEPTANCE REQUIRED | 62f83216be22c4e02bab505c591792923abbad81 |

## Historical execution evidence (2026-12-10, source `62f83216be22c4e02bab505c591792923abbad81`)

- Fresh disposable database `todir_inventory_closure_20261210v` was created
  through the local PostgreSQL container, migrated and seeded by the canonical
  DbMigrator at **328/328** scripts with separate `postgres` admin and
  `erp_app` runtime credentials.
- `dotnet test backend/Tests/Modules/Inventory/InventoryTests.csproj -c Release
  --no-restore --nologo --logger 'console;verbosity=minimal'` passed **24/24**
  on that fresh runtime. This includes the real PostgreSQL reservation race,
  expiry exactly-once/read no-write checks, FIFO/Moving Average valuation,
  reversals, serial/lot/scan, count, transfer and Ledger fact assertions.
- The targeted costing unit suite passed **10/10**, including the exact
  business vectors T05 and T06. The transfer conservation fixture was corrected
  to compare the pre-existing in-transit baseline rather than assume an empty
  shared fixture; the targeted rerun passed **1/1** and the fresh full suite
  passed **24/24**.
- A reusable [Inventory Operational Recovery Runbook](../runbooks/inventory-operational-recovery.md)
  was published. It is not yet counted as a complete IN34 operational drill.

The failed rerun against reused database `todir_inventory_acceptance_20261210z`
was diagnosed as stale fixture state (`6` pre-existing in-transit units), not
silently waived. The corrected baseline-relative assertion and fresh runtime
run are the current evidence. A separate exploratory FIFO cleanup attempt was
rejected by the business invariant `inventory.reversal_fifo_layer_consumed`;
the original movement/valuation lineage was preserved and the cleanup was not
used as acceptance evidence.

## Execution queue

1. Run the `NOT RUN` and `PARTIAL` rows in dependency order, starting with
   exact financial/UOM/valuation vectors and owner-module fixtures.
2. Execute browser scope-revocation, failure/retry, ambiguity and direct-post
   journeys against a fresh disposable database.
3. Run calibrated large-population/concurrency/effort workloads and bind
   measurements to the current source SHA.
4. Rebind Sales/Collections, migration upgrade, affected owner regressions and
   security/release gates after the final code change.
5. Request IN35 human operational signoff only after no mandatory engineering
   row remains open. Until then the mission is not ready for explicit
   operational acceptance.

## Current closure execution additions (2026-12-10)

The following local checks were executed against historical source `62f83216be22c4e02bab505c591792923abbad81` after the then-current bounded Inventory changes. They remain historical regression evidence for owner modules and tooling; they do not promote an exact T/IN oracle unless that oracle's independent fixture and expected result is also recorded in its row above.

| Check | Command / environment | Result |
|---|---|---|
| Frontend TypeScript | `GOMAXPROCS=1`, `NODE_OPTIONS=--max-old-space-size=768`, `pnpm run typecheck` | PASS; clean exit, no diagnostics |
| Manufacturing owner suite | `dotnet test backend/Tests/Modules/Manufacturing/ManufacturingTests.csproj -c Release --no-restore --nologo --logger 'console;verbosity=minimal'` | PASS 16/16 |
| FixedAssets owner suite | `dotnet test backend/Tests/Modules/FixedAssets/FixedAssetsTests.csproj -c Release --no-restore --nologo --logger 'console;verbosity=minimal'` | PASS 3/3 |
| Planning owner suite | `dotnet test backend/Tests/Modules/Planning/PlanningTests.csproj -c Release --no-restore --nologo --logger 'console;verbosity=minimal'` | PASS 6/6 |
| Accounting owner suite | Same command with `TODIR_ACCOUNTING_TEST_CONNECTION` bound to disposable PostgreSQL `todir_inventory_acceptance_20261210z` on port 15433 | PASS 8/8 |
| Projects owner suite | Same command with `TODIR_PROJECTS_TEST_CONNECTION` bound to disposable PostgreSQL `todir_inventory_acceptance_20261210z` on port 15433 | PASS 22/22 |
| Service owner suite | Same command with `TODIR_SERVICE_TEST_CONNECTION` bound to disposable PostgreSQL `todir_inventory_acceptance_20261210z` on port 15433 | PASS 5/5 |
| Inventory costing/closure unit suite | `dotnet test backend/Tests/Modules/Inventory/InventoryTests.csproj -c Release --no-restore --nologo --filter 'FullyQualifiedName~InventoryCostingTests|FullyQualifiedName~InventoryClosureTests' --logger 'console;verbosity=minimal'` | PASS 10/10 |

The first Accounting and Projects invocations without their required connection variables were setup failures before test execution, not application failures. They were rerun with the approved disposable runtime and passed. These results close current owner-module regression gates only; the ledger remains `NOT COMPLETE` while exact financial reconciliations, remaining browser failure/revocation cases, calibrated performance/effort workloads, runbooks, and human operational approval remain open.

The 1,000-position test was additionally extended to page the balance
projection in ten bounded pages and assert all 1,000 positions, including the
final position after the first page. The targeted rerun passed **1/1** in
**44 seconds**; this is bounded T23 evidence, not a production capacity claim.

## Current execution evidence (2026-12-10, source `7bd121c3db0823bd68aed63178de8c3b9cecf38a`)

- Fresh disposable runtime `todir_inventory_closure_20261210y` completed
  canonical migration/seed at **328/328** scripts using separate `postgres`
  admin and `erp_app` runtime credentials. The independent T02 fixture passed
  **1/1** after proving a 12-unit reservation, a one-carton issue through that
  reservation, one-carton return, and factor-12 movement snapshots.
- Fresh disposable runtime `todir_inventory_closure_20261210aa` completed
  canonical migration/seed at **328/328** scripts. The complete Inventory test
  project passed **28/28** in **53 seconds** with the runtime role `erp_app`,
  including T01, T02, T04, T12 and the valued Inventory/Ledger reconciliation
  assertions. No admin connection was used by the test process.
