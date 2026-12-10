# Inventory Operational Excellence — Individual Closure Ledger

Status: `NOT_COMPLETE`

This ledger is the execution queue and the authoritative per-requirement
disposition for the current bounded baseline. It replaces grouped summaries;
an adjacent test count never promotes a row to PASS. `PASS (bounded)` means
the exact behavior named in the row has executable evidence, while a broader
requirement still has an explicit gap. `PARTIAL`, `NOT RUN`, and `OWNER
ACCEPTANCE REQUIRED` remain open work. Current implementation assessment SHA:
`66f5f455079947ecd59d796d3d2f04ea949fb2dd`. Documentation/push SHA is
reported by the final Git verification because a commit cannot contain its
own hash.

## INV-01–INV-28 findings

| ID | Exact requirement | Implemented behavior / valid evidence | Missing behavior or evidence; executable action | Disposition | Tested source SHA |
|---|---|---|---|---|---|
| INV-01 | Remove runtime fixtures; real scoped lots/serials lists, zero stock before receipt, reload/second-session truth. | Catalog-backed lots/serials and populated traceability are exercised by the real browser run 9/9. | New-lot/no-receipt and second-tenant fixture still need an independent API/browser oracle. | PARTIAL | 66f5f455079947ecd59d796d3d2f04ea949fb2dd |
| INV-02 | Show actual source lineage or an explicit unavailable state; never fabricate trace. | Fabricated trace fields were removed and unavailable lineage is stated. | Create a real receipt/return/issue chain and assert each detail/history field after reload. | PARTIAL | 66f5f455079947ecd59d796d3d2f04ea949fb2dd |
| INV-03 | Real transfer list/detail with pending, shipped, partial and received states across refresh/actors. | Instant and multi-line In-Transit shipment/partial receipt/final custody pass on PostgreSQL and browser 9/9. | Browser-level permission revocation and lost response between transitions remain unexecuted. | PARTIAL | 66f5f455079947ecd59d796d3d2f04ea949fb2dd |
| INV-04 | Read real reservation allocation/source and persist release/cancel results. | Bounded reservation reads and read-path no-write behavior exist. | Owner-linked reservation creation/release/cancel and expiry-worker oracle required. | PARTIAL | 66f5f455079947ecd59d796d3d2f04ea949fb2dd |
| INV-05 | Server-owned adjustment queue with actual approval/posting and refresh/access truth. | Adjustment and count posting paths are server-owned; blind count approval/posting passed in browser. | Dedicated adjustment queue approval/risk/revocation oracle remains. | PARTIAL | 66f5f455079947ecd59d796d3d2f04ea949fb2dd |
| INV-06 | Read actual opening operations/evidence; never infer opening from UI state. | Opening is movement-history-backed and no local demo rows remain. | Valued opening import and independent accounting evidence remain. | PARTIAL | 66f5f455079947ecd59d796d3d2f04ea949fb2dd |
| INV-07 | No fallback identity; require valid variant/effective unit/conversion; test non-seeded tenant and alternate UOM. | Forms use Catalog-owned identity/UOM and blank required choices. | Non-seeded tenant plus alternate-UOM mutation oracle remains. | PARTIAL | 66f5f455079947ecd59d796d3d2f04ea949fb2dd |
| INV-08 | Use Catalog UOM, entered unit, decimal precision and frozen backend conversion. | Catalog UOM selection and decimal quantities are implemented. | End-to-end frozen-factor receipt/issue/transfer fixture remains. | PARTIAL | 66f5f455079947ecd59d796d3d2f04ea949fb2dd |
| INV-09 | Manual reservation has real source identity or authorized owner source; never fake lineage. | Constant source identity was removed. | Real source-linked reservation lifecycle is not independently proven. | PARTIAL | 66f5f455079947ecd59d796d3d2f04ea949fb2dd |
| INV-10 | Resolve valid currency/cost owner; separate cost view/change permission; support non-valuated stock. | SAR/quantity defaults removed; cost fields are not exposed in restricted transfer responses. | Valuated/non-valuated two-currency owner fixture remains. | PARTIAL | 66f5f455079947ecd59d796d3d2f04ea949fb2dd |
| INV-11 | Stable logical command identity through lost response/retry; changed payload conflicts across cross-module paths. | Transfer and scanner replay are durable; Inventory 22/22 and browser 9/9 prove no duplicate effects. | Complete receipt/issue/adjustment/cross-owner retry matrix remains. | PARTIAL | 66f5f455079947ecd59d796d3d2f04ea949fb2dd |
| INV-12 | Reproduce multi-position count-line collision; use unique IDs, rollback and 1,000+ positions. | Unique count-line IDs, rollback and 1,000-position count are proven; posted operation lineage is now persisted and asserted. | No material gap for the implemented count identity path; broader count matrix remains under INV-21/22. | PASS (bounded) | 66f5f455079947ecd59d796d3d2f04ea949fb2dd |
| INV-13 | Validate distinct warehouses/locations and reject identical resolved position. | Same-warehouse distinct locations pass; identical position rejection is in PostgreSQL 22/22. | None for the stated invariant. | PASS (bounded) | 66f5f455079947ecd59d796d3d2f04ea949fb2dd |
| INV-14 | Resolve actual source/destination scope and reauthorize every read/write transition. | Real API source-only ship, destination-only receipt, revocation, cross-entity denial and cost redaction pass. | Browser-level revocation/reload journey and all list/detail routes remain. | PARTIAL | 66f5f455079947ecd59d796d3d2f04ea949fb2dd |
| INV-15 | Separate complete server aggregates from paged details; critical item after first page must not be omitted. | Server aggregate and bounded cursor page exist. | Fresh >500 critical-after-page oracle is not recorded in the current continuation. | PARTIAL | 66f5f455079947ecd59d796d3d2f04ea949fb2dd |
| INV-16 | Reads do not mutate/expire reservations; worker expiry is deterministic and exactly once. | Read-side expiry/outbox writes were removed and regression exists. | Worker expiry/release exact-once and lag semantics require a fresh oracle. | PARTIAL | 66f5f455079947ecd59d796d3d2f04ea949fb2dd |
| INV-17 | Bounded batched owner read with full aggregate, cursor/coverage and no N+1. | Bounded balance/line pages and server aggregates exist. | Multi-variant owner population and query-plan/no-N+1 measurement remain. | PARTIAL | 66f5f455079947ecd59d796d3d2f04ea949fb2dd |
| INV-18 | POS/Sales UOM conversion and source identity are correct; preserve unknown historical origin. | POS suite and Sales/POS source contracts are retained. | Exact 1 carton=12 base-unit reserve/issue/return oracle is not current evidence. | PARTIAL | 66f5f455079947ecd59d796d3d2f04ea949fb2dd |
| INV-19 | Valued receiving/production output uses owner cost/currency and immutable Ledger valuation. | FinanceBase/Ledger suites and owner seams exist. | Independent valued Purchasing and Manufacturing output reconciliation remains. | PARTIAL | 66f5f455079947ecd59d796d3d2f04ea949fb2dd |
| INV-20 | Return movement keeps return purpose/source/cost/original operation and is not credit-only stock. | Explicit `Return` operation purpose is persisted. | Full correction/return lineage and cross-period financial oracle remains. | PARTIAL | 66f5f455079947ecd59d796d3d2f04ea949fb2dd |
| INV-21 | Count approval/cutoff/concurrency rules cannot be bypassed by posting endpoint. | Blind approval, self-approval denial and posting policy checks pass in browser/PostgreSQL. | Routine-vs-exception policy, cutoff and movement-race matrix remains. | PARTIAL | 66f5f455079947ecd59d796d3d2f04ea949fb2dd |
| INV-22 | Inline keyboard/scanner count, scoped population, blind mode, progress, batch validation and large counts. | Inline batch entry, scanner replay, scoped/blind counting and 1,000 positions pass. | Ambiguous identity interaction across the complete session and effort measurements remain. | PARTIAL | 66f5f455079947ecd59d796d3d2f04ea949fb2dd |
| INV-23 | Authorized expiry/quarantine/disposition path exists while ordinary pick remains blocked. | Expiry guard is preserved for ordinary paths. | Authorized scrap/quarantine disposition oracle is not executed. | PARTIAL | 66f5f455079947ecd59d796d3d2f04ea949fb2dd |
| INV-24 | Mixed currencies fail closed or remain grouped; valuation reconciles with aligned date/currency. | Mixed-currency aggregation fail-closed behavior exists. | Full Ledger/valuation/date reconciliation is not current evidence. | PARTIAL | 66f5f455079947ecd59d796d3d2f04ea949fb2dd |
| INV-25 | Promised delivery date is owner-sourced; unknown remains unknown. | No fabricated date is added. | Actual Purchasing promised-date fixture is required. | PARTIAL | 66f5f455079947ecd59d796d3d2f04ea949fb2dd |
| INV-26 | Resolve trusted workspace/default assignment; ambiguous choices are explicit; no fake source/default quantity/UOM/currency. | Forms are source-driven, blank when ambiguous, and use Catalog UOMs; browser forms are real. | Business timezone/posting policy across every form needs a complete journey matrix. | PARTIAL | 66f5f455079947ecd59d796d3d2f04ea949fb2dd |
| INV-27 | Preserve slice tests and add unmocked real-stack owner-document lifecycle tests. | Real API/PostgreSQL/Vite/Chromium 9/9 exists with no financial/auth mocks. | Full owner-document lifecycle coverage beyond Inventory remains. | PARTIAL | 66f5f455079947ecd59d796d3d2f04ea949fb2dd |
| INV-28 | Unknown authorization fails closed; no cost/source disclosure or stale cross-context cache. | API scope/revocation/cost-redaction and English/Arabic browser boundaries are proven. | Full read/list/export/revocation browser matrix remains. | PARTIAL | 66f5f455079947ecd59d796d3d2f04ea949fb2dd |

## T01–T48 acceptance oracles

| ID | Exact oracle | Current evidence | Required executable action / gap | Disposition | Tested source SHA |
|---|---|---|---|---|---|
| T01 | Receipt 100, issue 30, reserve 20 → on-hand 70, reserved 20, free 50; release → free 70. | Related movement/reservation tests only. | Independent fixture with exact expected values. | NOT RUN | 66f5f455079947ecd59d796d3d2f04ea949fb2dd |
| T02 | Carton 12 base units; reserve/issue/return use exactly 12, with frozen factor. | Catalog UOM contracts and POS suite. | Exact four-owner UOM fixture. | NOT RUN | 66f5f455079947ecd59d796d3d2f04ea949fb2dd |
| T03 | Exact lost-response replay is same operation; changed payload conflicts. | Transfer/scanner replay pass; receipt/issue matrix absent. | Run receipt, issue, transfer, count and owner retry fixture. | PARTIAL | 66f5f455079947ecd59d796d3d2f04ea949fb2dd |
| T04 | Concurrent issues 8 from free 10 permit exactly one completion. | Purchasing concurrency is separate; no exact Inventory issue race. | Two-command PostgreSQL issue race. | NOT RUN | 66f5f455079947ecd59d796d3d2f04ea949fb2dd |
| T05 | FIFO 10@5 + 10@7; issue 12 → cost 64, carry 56. | No exact current FIFO vector. | Execute independent FIFO/Ledger fixture. | NOT RUN | 66f5f455079947ecd59d796d3d2f04ea949fb2dd |
| T06 | Moving average 10@5 + 10@7; issue 12 → value 72, carry 48. | No exact current moving-average vector. | Execute exact valuation fixture. | NOT RUN | 66f5f455079947ecd59d796d3d2f04ea949fb2dd |
| T07 | Non-valuated quantity has no fabricated zero financial value; service is non-stock. | Non-valuated paths exist; no exact independent fixture. | Prove API/Ledger absence with two products. | PARTIAL | 66f5f455079947ecd59d796d3d2f04ea949fb2dd |
| T08 | Instant transfer 10 A→B; entity total unchanged and no consumption/duplicate valuation. | Fresh PostgreSQL transfer conservation and browser instant transfer pass. | None for covered path. | PASS (bounded) | 66f5f455079947ecd59d796d3d2f04ea949fb2dd |
| T09 | Same warehouse, distinct locations allowed; identical resolved position rejected. | PostgreSQL 22/22. | None for stated oracle. | PASS (bounded) | 66f5f455079947ecd59d796d3d2f04ea949fb2dd |
| T10 | Ship 10, receive 6 then 4; transit/destination quantities and replay exact. | Multi-line/partial/final receipt PostgreSQL and browser pass. | None for covered document path. | PASS (bounded) | 66f5f455079947ecd59d796d3d2f04ea949fb2dd |
| T11 | Destination shortage/damage retains real outstanding custody or approved disposition. | No shortage/damage disposition fixture. | Execute partial shortage/damage fixture. | NOT RUN | 66f5f455079947ecd59d796d3d2f04ea949fb2dd |
| T12 | Quality hold 15/100 then release 5 preserves total and changes free 85→90. | Quality suite only; no exact Inventory fixture. | Execute hold/release quantity reconciliation. | NOT RUN | 66f5f455079947ecd59d796d3d2f04ea949fb2dd |
| T13 | Expired lot normal pick denied; authorized scrap changes quantity with evidence. | Normal expiry guard retained. | Execute authorized disposition fixture. | PARTIAL | 66f5f455079947ecd59d796d3d2f04ea949fb2dd |
| T14 | Lot/serial without receipt has zero on-hand and truthful identity/dates. | Real traceability read path; no create/no-receipt oracle. | Execute create/reload/second-session fixture. | PARTIAL | 66f5f455079947ecd59d796d3d2f04ea949fb2dd |
| T15 | Serial receives/dispatches once; duplicate/over-quantity rejected; history complete. | Serial contracts exist; exact lifecycle not run. | Execute serial lifecycle fixture. | NOT RUN | 66f5f455079947ecd59d796d3d2f04ea949fb2dd |
| T16 | Two-plus-position count has unique IDs and complete snapshot. | PostgreSQL 22/22 plus 1,000-position case. | None for stated identity oracle. | PASS (bounded) | 66f5f455079947ecd59d796d3d2f04ea949fb2dd |
| T17 | Snapshot 20, issue 3, count 16 → expected 17, variance -1; later movement preserved. | Count snapshot/movement reconciliation is partially covered. | Exact independent timing fixture. | PARTIAL | 66f5f455079947ecd59d796d3d2f04ea949fb2dd |
| T18 | Blind user never receives expected/count/difference, including API/cache. | Browser redaction and backend blind-data protection pass. | None for covered blind-read boundary. | PASS (bounded) | 66f5f455079947ecd59d796d3d2f04ea949fb2dd |
| T19 | Above-policy count requires independent review; no self-approval or bypass. | Browser 9/9 proves self-denial, independent approval and posting. | Execute configurable threshold variants. | PASS (bounded) | 66f5f455079947ecd59d796d3d2f04ea949fb2dd |
| T20 | Routine authorized zero-variance count posts no adjustment and completes audit. | No exact zero-variance oracle in current evidence. | Execute routine direct-post fixture. | NOT RUN | 66f5f455079947ecd59d796d3d2f04ea949fb2dd |
| T21 | Approval/posting race revalidates actor/scope/version/policy/period; one posting. | Policy and version checks exist; no exact race oracle. | Concurrent approval/post fixture. | PARTIAL | 66f5f455079947ecd59d796d3d2f04ea949fb2dd |
| T22 | Reservation read does not write; expiry worker exactly once and free stock is consistent. | Read no-write regression exists. | Fresh worker expiry/recovery fixture. | PARTIAL | 66f5f455079947ecd59d796d3d2f04ea949fb2dd |
| T23 | >500 balances aggregate completely; critical item after first page is not omitted. | Bounded paging/aggregate implemented. | Fresh >500 population and last-row oracle. | NOT RUN | 66f5f455079947ecd59d796d3d2f04ea949fb2dd |
| T24 | Warehouse/branch scope controls reads, ship and receive. | Real API authorization/revocation 1/1; browser not complete. | Browser source/destination actor journey. | PARTIAL | 66f5f455079947ecd59d796d3d2f04ea949fb2dd |
| T25 | Cost-restricted user performs physical task without cost in API/UI/history/export. | API document cost redaction and authorization pass. | History/export and browser cost boundary. | PARTIAL | 66f5f455079947ecd59d796d3d2f04ea949fb2dd |
| T26 | Cross-tenant/entity IDs and revoked access fail closed with no leakage. | Real API cross-entity/revocation pass. | Browser and all read/detail routes. | PARTIAL | 66f5f455079947ecd59d796d3d2f04ea949fb2dd |
| T27 | Partial sales fulfillment/return changes actual issue/return only; credit-only return no stock. | Sales/POS bounded suites pass. | Exact partial fulfillment/return independent fixture. | PARTIAL | 66f5f455079947ecd59d796d3d2f04ea949fb2dd |
| T28 | POS cash/card/anonymous/named/offline recovery moves stock once and retains latency gate. | POS 16/16 historical accepted. | Rebind exact oracle to current SHA/runtime. | PARTIAL | 66f5f455079947ecd59d796d3d2f04ea949fb2dd |
| T29 | PO partial receipt/return/quality hold; owner remaining qty and financial credit are correct. | Purchasing recovery/policy slices pass. | Full partial/return/quality/financial fixture. | PARTIAL | 66f5f455079947ecd59d796d3d2f04ea949fb2dd |
| T30 | Valued PO receipt and manufacturing output reconcile immutable cost/currency/Ledger. | Owner seams and module suites exist. | Independent two-owner valuation fixture. | NOT RUN | 66f5f455079947ecd59d796d3d2f04ea949fb2dd |
| T31 | Production issue/return/output and service parts preserve source/UOM/cost and no duplicate completion. | Service 2/2 and focused Projects evidence. | Manufacturing plus complete service parts fixture. | PARTIAL | 66f5f455079947ecd59d796d3d2f04ea949fb2dd |
| T32 | Project consumption/reversal and asset candidate have one actual owner event. | Projects focused cases pass. | FixedAssets and exact reversal/asset fixture. | PARTIAL | 66f5f455079947ecd59d796d3d2f04ea949fb2dd |
| T33 | Cross-period reversal retains original and posts signed compensating entries. | No exact current fixture. | Execute period/cutoff financial oracle. | NOT RUN | 66f5f455079947ecd59d796d3d2f04ea949fb2dd |
| T34 | Mixed units/currencies are not meaninglessly summed; known/unknown stay separate. | Mixed-currency fail-closed path exists. | Independent mixed unit/currency report fixture. | PARTIAL | 66f5f455079947ecd59d796d3d2f04ea949fb2dd |
| T35 | API failure differs from truly empty; retry is available and no demo data appears. | Real empty/rows browser paths exist. | Inject controlled read failure and assert state-specific UI. | NOT RUN | 66f5f455079947ecd59d796d3d2f04ea949fb2dd |
| T36 | Reload/second user/restart reflects server truth. | Browser refresh and independent approver pass. | Add process-restart/second-actor verification across transfer/count. | PARTIAL | 66f5f455079947ecd59d796d3d2f04ea949fb2dd |
| T37 | Simple warehouse and complex locations expose only necessary fields with same invariants. | Warehouse/location modes and scoped count UI exist. | Real comparative effort/field necessity oracle. | PARTIAL | 66f5f455079947ecd59d796d3d2f04ea949fb2dd |
| T38 | 20-line receipt/issue/transfer avoids repeated source data and has stable intent/recovery. | Multi-line transfer browser proof; no 20-line mixed operation. | 20-line receipt/issue/transfer workload. | PARTIAL | 66f5f455079947ecd59d796d3d2f04ea949fb2dd |
| T39 | Middle-line batch failure/broker redelivery has correct boundaries and no double stock/Ledger. | Broker/worker suites exist; no exact middle-line Inventory oracle. | Execute failure/redelivery fixture and reconcile effects. | PARTIAL | 66f5f455079947ecd59d796d3d2f04ea949fb2dd |
| T40 | 1,000+ count with simultaneous movement has complete progress/no lost updates and measured locks. | 1,000-position count pass; no simultaneous movement/lock measurement. | Concurrent count movement workload. | PARTIAL | 66f5f455079947ecd59d796d3d2f04ea949fb2dd |
| T41 | Fresh migration and forward upgrade preserve invariants, seed, checksums, RLS and no reset. | Fresh/upgrade migration evidence and checksum gates pass. | Rebind final migration evidence to current SHA. | PASS (bounded) | 66f5f455079947ecd59d796d3d2f04ea949fb2dd |
| T42 | Sales 2,200 EGP and Collections 622,815/30,550/592,265 EGP remain exact. | Accepted historical baselines are preserved. | Final local re-run against current final baseline. | PARTIAL | 66f5f455079947ecd59d796d3d2f04ea949fb2dd |
| T43 | Downstream contracts pass; disabled optional module has graceful absence and no route. | Architecture/API drift and owner suites pass historically. | Current full affected consumer/release run. | PARTIAL | 66f5f455079947ecd59d796d3d2f04ea949fb2dd |
| T44 | Arabic/English desktop/mobile, scanner/keyboard, market wording, focus and result states work. | Arabic/English screenshots and 9/9 browser flow pass. | Complete keyboard/ambiguous/error/focus matrix. | PARTIAL | 66f5f455079947ecd59d796d3d2f04ea949fb2dd |
| T45 | Interrupted session/lost connection has durable state/retry without false success. | Lost-response scanner replay passes; transfer retry backend exists. | Browser transfer permission/lost-response recovery. | PARTIAL | 66f5f455079947ecd59d796d3d2f04ea949fb2dd |
| T46 | Measure inputs/clicks/re-entry/confirmations/time for 1/20/100 lines; no repeated known fields/approvals. | No accepted measurement record. | Controlled local user-effort study. | NOT RUN | 66f5f455079947ecd59d796d3d2f04ea949fb2dd |
| T47 | Signed movement sum equals balances and valued entries reconcile to control balance/date/currency. | Movement/balance invariants are tested in bounded Inventory cases. | Independent signed/valued Ledger reconciliation. | PARTIAL | 66f5f455079947ecd59d796d3d2f04ea949fb2dd |
| T48 | Concurrent operational/analytical reads use read-only snapshot, no expiry writes/blocking and bounded coverage. | Read-side no-write regression passes. | Concurrent workload and latency/lock measurement. | PARTIAL | 66f5f455079947ecd59d796d3d2f04ea949fb2dd |

## IN00–IN35 canonical exit gates

| ID | Exact requirement | Current evidence | Missing behavior/evidence; executable action | Disposition | Tested source SHA |
|---|---|---|---|---|---|
| IN00 | ADRs approve ownership, optional architecture, Default Location, Movement/Balance, Reservation/On Hand, costing, valuation boundary and permanent history. | Canonical Module Pack and architecture decisions are present. | Reconcile ledger to each ADR and record no contradiction. | PASS (documented) | 66f5f455079947ecd59d796d3d2f04ea949fb2dd |
| IN01 | business_inventory schema, FORCE RLS, tenant/entity-safe FKs, exact decimals, UUIDv7 and isolated tests. | Fresh migrations, RLS tests and architecture gates pass. | Final current-SHA migration/checksum rebind. | PASS (bounded) | 66f5f455079947ecd59d796d3d2f04ea949fb2dd |
| IN02 | Activation supports simple Main Warehouse without configuring locations. | Seed/runtime supports Main Warehouse. | Explicit activation acceptance not separately rerun. | PARTIAL | 66f5f455079947ecd59d796d3d2f04ea949fb2dd |
| IN03 | WarehouseOnly, Locations and HierarchicalLocations work concurrently in one tenant. | Location-scoped count and warehouse-only paths exist. | One-tenant three-mode fixture. | NOT RUN | 66f5f455079947ecd59d796d3d2f04ea949fb2dd |
| IN04 | Product profile controls stocked/non-stocked, quantity/lot/serial, valuation/costing and negative-stock policy. | Profiles and policy controls exist; Inventory suite passes. | Cross-profile owner fixture. | PARTIAL | 66f5f455079947ecd59d796d3d2f04ea949fb2dd |
| IN05 | Every confirmed quantity change creates immutable movement; no external direct write. | Inventory movement contract and conservation tests pass. | Cross-owner immutable write-denial oracle. | PARTIAL | 66f5f455079947ecd59d796d3d2f04ea949fb2dd |
| IN06 | Current balance is strongly consistent and rebuildable. | Balance projection and movement tests pass. | Projection rebuild/mismatch runbook and oracle. | PARTIAL | 66f5f455079947ecd59d796d3d2f04ea949fb2dd |
| IN07 | Base UOM normalization plus entered UOM/factor snapshot. | Catalog UOM path is wired. | Exact factor snapshot fixture. | PARTIAL | 66f5f455079947ecd59d796d3d2f04ea949fb2dd |
| IN08 | Simple and advanced receipt workflows use the same movement truth. | Purchasing receipt vertical is bounded and Inventory receipt is transactional. | Complete simple/advanced cross-owner reconciliation. | PARTIAL | 66f5f455079947ecd59d796d3d2f04ea949fb2dd |
| IN09 | Issue supports delivery, internal use, authorized manual issue, returns/scrap without Sales/Invoicing owning stock. | Issue/return contracts exist. | Full source-purpose fixture and scrap path. | PARTIAL | 66f5f455079947ecd59d796d3d2f04ea949fb2dd |
| IN10 | Instant and In-Transit transfers preserve quantity and exact history. | PostgreSQL/browser multi-line transfer and partial receipt pass. | Browser revocation/recovery remains. | PARTIAL | 66f5f455079947ecd59d796d3d2f04ea949fb2dd |
| IN11 | Optional reservations prevent accidental over-reservation under concurrency. | Reservation modes and bounded reads exist. | Exact reservation race/worker fixture. | NOT RUN | 66f5f455079947ecd59d796d3d2f04ea949fb2dd |
| IN12 | Product/warehouse/location/lot/serial/document/as-of history is queryable. | Traceability and movement-backed views exist. | Full cross-key history fixture. | PARTIAL | 66f5f455079947ecd59d796d3d2f04ea949fb2dd |
| IN13 | Lot quantities, expiry and traceability are exact. | Lots/traceability rows are real and expiry guards remain. | Lot mutation/expiry disposition oracle. | PARTIAL | 66f5f455079947ecd59d796d3d2f04ea949fb2dd |
| IN14 | One serial cannot exist/issue twice; lifecycle is queryable. | Serial support exists. | Exact duplicate serial/lifecycle fixture. | NOT RUN | 66f5f455079947ecd59d796d3d2f04ea949fb2dd |
| IN15 | Available/Hold/Damaged statuses preserve On Hand without a separate truth. | Status/movement paths exist. | Exact hold/release/damaged reconciliation. | PARTIAL | 66f5f455079947ecd59d796d3d2f04ea949fb2dd |
| IN16 | Physical count supports simple, scoped and live operation without global freeze. | Inline, scoped, blind and 1,000-position browser proof. | Live simultaneous movement oracle. | PARTIAL | 66f5f455079947ecd59d796d3d2f04ea949fb2dd |
| IN17 | Adjustments always leave movement/reason/approval history. | Count posted-line operation lineage is now persisted/asserted. | General adjustment queue and audit fixture. | PARTIAL | 66f5f455079947ecd59d796d3d2f04ea949fb2dd |
| IN18 | Opening quantity/value and traceability imports are idempotent. | Opening read path exists. | Actual import/idempotency fixture. | NOT RUN | 66f5f455079947ecd59d796d3d2f04ea949fb2dd |
| IN19 | Valuation entries separate quantity and value truth. | Valuation contracts exist. | Valued owner integration oracle. | NOT RUN | 66f5f455079947ecd59d796d3d2f04ea949fb2dd |
| IN20 | Moving Average golden vectors/property tests pass at scale. | No exact current golden-vector evidence. | Execute vectors/property suite. | NOT RUN | 66f5f455079947ecd59d796d3d2f04ea949fb2dd |
| IN21 | FIFO golden vectors/property tests pass at scale. | No exact current golden-vector evidence. | Execute vectors/property suite. | NOT RUN | 66f5f455079947ecd59d796d3d2f04ea949fb2dd |
| IN22 | Inventory emits semantic Facts; Ledger creates Journal Entries. | Ledger owner suite and Inventory outbox contracts exist. | Actual valued receipt/output fact-to-Journal fixture. | PARTIAL | 66f5f455079947ecd59d796d3d2f04ea949fb2dd |
| IN23 | Carrying value reconciles to GL control balance. | No current independent reconciliation record. | Exact value/GL control fixture. | NOT RUN | 66f5f455079947ecd59d796d3d2f04ea949fb2dd |
| IN24 | Cost correction/revaluation never rewrites original Movement. | Immutable movement architecture exists. | Actual correction/revaluation fixture. | NOT RUN | 66f5f455079947ecd59d796d3d2f04ea949fb2dd |
| IN25 | Backdating/period locks are deterministic and controlled. | Posting dates exist in forms/contracts. | Period lock/backdate fixture. | NOT RUN | 66f5f455079947ecd59d796d3d2f04ea949fb2dd |
| IN26 | Optional Putaway disabled mode adds no burden. | No new mandatory putaway workflow added. | Toggle-off acceptance fixture. | PARTIAL | 66f5f455079947ecd59d796d3d2f04ea949fb2dd |
| IN27 | Optional Picking disabled mode gives clear source instructions when enabled. | No complete picking workflow evidence. | Enabled/disabled picking fixture. | NOT RUN | 66f5f455079947ecd59d796d3d2f04ea949fb2dd |
| IN28 | Product/location/lot/serial scan flows are validated. | Scanner replay and session-wide resolution paths are implemented. | Ambiguous lot/location/serial browser interaction. | PARTIAL | 66f5f455079947ecd59d796d3d2f04ea949fb2dd |
| IN29 | Replenishment suggestions do not mutate stock until confirmed. | No replenishment implementation in this mission. | Governed owner capability or approved deferral required. | OWNER DECISION REQUIRED | 66f5f455079947ecd59d796d3d2f04ea949fb2dd |
| IN30 | Sales/Purchasing/Invoicing/POS integrate through contracts only. | Architecture/API drift and selected owner suites pass. | Complete cross-owner financial/lineage fixture. | PARTIAL | 66f5f455079947ecd59d796d3d2f04ea949fb2dd |
| IN31 | Reports are paginated/indexed and have no N+1. | Bounded pages and aggregates exist. | Query-plan and larger population measurement. | PARTIAL | 66f5f455079947ecd59d796d3d2f04ea949fb2dd |
| IN32 | Warehouse/cost/adjustment/count permissions and audit pass. | API authorization, revocation, cost redaction, blind approval pass. | Complete route/export/audit matrix. | PARTIAL | 66f5f455079947ecd59d796d3d2f04ea949fb2dd |
| IN33 | Benchmarks include millions, hot SKU, 500-line, reservation/serial races, large count, rebuild, broker outage and Ledger rollback. | Only bounded local 1,000-position and one-worker browser evidence is current. | Execute calibrated workload suite; do not claim production capacity. | NOT RUN | 66f5f455079947ecd59d796d3d2f04ea949fb2dd |
| IN34 | Runbooks cover projection/value mismatch, stuck transfer, opening failure, recalculation, rebuild and RLS incident; no manual SQL stock correction. | Migration/checksum and bounded recovery records exist. | Publish and verify complete operational runbooks. | PARTIAL | 66f5f455079947ecd59d796d3d2f04ea949fb2dd |
| IN35 | Product Architect, Warehouse Lead, Senior Accountant, Backend/Frontend Leads, Performance Engineer and QA/Security sign off before pilot. | Human operational approval is intentionally not fabricated. | Obtain explicit human signoff after technical gates. | OWNER ACCEPTANCE REQUIRED | 66f5f455079947ecd59d796d3d2f04ea949fb2dd |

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

The following local checks were executed against source `66f5f455079947ecd59d796d3d2f04ea949fb2dd` after the latest bounded Inventory changes. They are regression evidence for owner modules and tooling; they do not promote an exact T/IN oracle unless that oracle's independent fixture and expected result are also recorded in its row above.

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
