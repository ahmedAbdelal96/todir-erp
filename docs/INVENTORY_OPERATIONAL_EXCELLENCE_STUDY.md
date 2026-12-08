# Inventory & Warehouse Operational Excellence
## Code-grounded product and architecture study — TODIR

**Baseline:** `160b6a5e7f6a31ff339081a52f50d114069f3bf7` (`origin/dev`, verified during review).  
**Date:** 2026-12-08.  
**Disposition:** Static design review and proposed target design; **not an implementation release, runtime acceptance, or unconditional authorization to start coding**.  
**Purpose:** Make daily inventory work fast, trustworthy and low-touch without breaking the modules that rely on it. Establish a reliable operational foundation before Inventory Analysis.

## 1. Executive decision

Retain the existing PostgreSQL-authoritative movement ledger, balance projection, transaction coordination, inventory profiles, reservation lifecycle, valuation state/layers, outbox, and module-owned capabilities. Do not replace Inventory with a new WMS or create a second stock database. The current backend provides substantial domain primitives, but the actual UI has persisted-data gaps, dangerous defaults, and inefficient workflows. Cross-module quantity, source identity, valuation, authorization and failure recovery need explicit verification.

The target is **record the physical fact once, derive everything already known, execute routine authorized transactions directly, route only meaningful exceptions to an authorized person, and preserve independent financial and custody controls**. Physical receipt, dispatch, count and quality observation cannot be inferred merely from a document. A human confirmation of a physical fact is not the same as managerial approval.

Do not implement analytics on top of fake operational records, truncated balances, ambiguous movement lineage, or unreconciled valuation. Do not use the optimization as permission to rewrite Sales, POS, Purchasing or Manufacturing.

### Evidence classification

- **C (confirmed in source):** specific implementation behavior directly visible at the pinned SHA; not necessarily a reproduced incident.
- **R (runtime risk):** code indicates a possible defect or contract mismatch; reproduce through authorized local integration tests before claiming impact.
- **D (design decision):** proposed target, not existing behavior. Preserve canonical locked requirements; update affected approved specifications through the existing decision register, not by silently overriding them.
- **V (verification obligation):** runtime/coverage/scale evidence still required.

All source references below are paths and approximate line ranges at the pinned baseline. They can be opened at `https://github.com/ahmedAbdelal96/todir-erp/blob/160b6a5e7f6a31ff339081a52f50d114069f3bf7/<path>#L<line>`. The module manifests indicate declared dependencies, not proof of runtime behavior. The review includes selected source bodies, contracts, schema, seed, controllers, frontend and test code; it is not a full repository-wide symbol/call-site analysis or a live database inspection. No repository files have been changed.

## 2. What the existing Inventory module actually owns

| Area | Source authority | Invariant to preserve |
|---|---|---|
| Warehouse/location | warehouse, location | Tenant/entity/branch ownership, active and usable locations; WarehouseOnly uses the hidden default location. |
| Product inventory profile | product_inventory_profile | StockTracked vs NonStocked; Quantity/Lot/Serial; NonValuated/Perpetual; MovingAverage/FIFO; negative stock and reservation policy. Service products must not be stock tracked. |
| Physical movement | inventory_operation, stock_movement_entry, movement_sequence | Immutable signed base-quantity movements, frozen conversion, original/reversal relationship, scope, operation identity, sequence. |
| Current quantity | stock_balance | Projection by variant, warehouse, location, status, lot and serial. No silent repair of unexplained projection differences. |
| Reservations | reservation, reservation_allocation, reservation_event | Reservation changes free stock, not physical stock; consumption and expiry must be correct and idempotent. |
| Transfers | inventory_transfer, transfer_receipt, transfer_event | Conservation of stock, custody, shipped/received/remaining, transit, partial receipt. |
| Lots and serials | lot, serial | Actual identity, dates, status, location and quantity; serial uniqueness. |
| Count and adjustments | physical_count, count_line, inventory_adjustment_request, inventory_policy | Actual count vs expected at count time, correct movements for variance, authorized approval and posting. |
| Valuation | valuation_entry, cost_state, cost_layer, cost_layer_consumption | Financial recognition based on immutable valuation history, correct cost method and currency. |
| Audit and messaging | inventory_audit, outbox | Immutable actor/source/correlation evidence and durable delivery. |
| Negative stock | negative_stock_condition | Expose actual shortfalls; distinguish policy-permitted from forbidden operations. |

Sources: `backend/Modules/Inventory/Entities/InventoryDomain.cs`; `DTOs/InventoryContracts.cs`; `Repositories/InventoryRepository.cs`; `backend/DbMigrator/Database/bootstrap/inventory-schema.sql` (including immutable-history triggers at 270–274 and forced RLS at 281); Inventory forward-fix migrations; `InventorySeed.cs`.

Key semantic boundaries:
- Physical on-hand, free/available, reserved, blocked, damaged, quality-held and in-transit are different facts. Do not add reserved stock a second time to on-hand. Do not clamp away negative-stock facts. Availability must apply the actual position eligibility rules (including lot expiry, picking location and warehouse lifecycle where relevant).
- Physical custody is established by Inventory, not by the invoice. Orders establish demand or expected supply, not actual movements.
- Cost state and FIFO layer keys are entity + product variant, not warehouse or lot. Warehouse/lot-level accounting value is not established by these tables. Do not invent a location-level cost truth.
- Current balance and historical stock-as-of have different semantics. `effective_at` is set from the operation execution clock; operational and posting dates are distinct. Current free stock cannot be historically reconstructed solely from movement quantities.
- Existing stock movement sequence is promising for immutable movement changes, but reservation, profile, warehouse, lot, serial and policy changes are not covered merely by that sequence. Prove any freshness guarantee across all relevant mutations.

## 3. Dependency and ownership map

| Consumer / owner | Actual dependency or observed path | Compatibility protection |
|---|---|---|
| Catalog → Inventory | `ICatalogCapabilities`, `IQuantityConversion`, effective allowed UOMs, variant identity/status. | Preserve effective conversions and rounding; do not use hardcoded unit IDs or current conversions to reinterpret frozen historical quantities. |
| FinanceBase → Inventory | Entity currency, posting-date checks, financial policies. | Currency comes from authoritative financial context; valued/nonvaluated behavior remains distinct. |
| Inventory → Ledger | `ApplyValuationAsync`, `PostInventoryValuationAsync`, accounting facts within transaction. | Maintain atomic valuation/quantity/posting; no duplicate GL; exact reversal and rounding. |
| Sales | `SalesService` 130–196 reservations and fulfillment, 244–248 physical return, 304–318 deliver-now; adapter `SalesInventoryCapabilities`. | Preserve partial fulfillment, cancellation/release, reservation source line, reversal recovery, no second manual issue. |
| POS | `PosService` 1024–1029 returns, 1721–1759 conversion/reservation/issue/recovery; POS hard-depends on inventory. | Preserve checkout latency, offline/recovery boundaries, exactly-once movements, restock disposition, base/entered UOM correctness. |
| Purchasing | `PurchasingService` 119–122 receipt, 200–204 return; `InventoryService` 180–210 maps physical receipt/return. | Correct received/open quantities, partial/over receipts, quality status, costs, supplier return vs financial credit. |
| Manufacturing | `ManufacturingExecutionService` 59–78 reserve/issue/return; 107–127 output/recovery. Manifest also consumes availability, valuation, sales demand and purchasing commitments. | Correct BOM/formula execution, units, requirement fulfillment, cost evidence and replay. Do not duplicate MRP. |
| Quality | `QualityRepository` 442–656 differentiates administrative holds from physical holds, uses inventory capabilities plus direct inventory SQL for scope lookup. | Preserve actual holds/release/scrap, cross-entity safety, no second quantity change for administrative records. Track existing direct SQL dependencies; do not add new cross-owner SQL. |
| Service | `ServiceService` 769–830 reserve/consume/return/reverse and movement evidence. | Preserve parts source identity, quantity and cost, idempotency/recovery and permission checks. Service billing is not inventory recognition. |
| Projects | manifest consumes `inventory.history`, `StockIssuedV1`, `StockReversedV1`; operation contains `project_id`, `task_id`, `cost_category`. | Verify event-to-cost attribution and reversals; do not duplicate project-cost recognition. No direct project mutation inferred from manifest alone. |
| FixedAssets | `FixedAssetRepository` 851–859 `GetInternalUseCapitalizationSourceAsync`; manifest consumes `StockIssuedV1`. | Capitalization candidate does not itself remove stock again; verify carrying value and source lineage. |
| Accounting | manifest optional `inventory.valuation`, Inventory reconciliation capability. | Match valuation to inventory control account, appropriate currency and date; no independent valuation calculation by UI. |
| Planning | `InventoryPlanningOwnerSource` exposes valuation deltas; manifest consumes history and valuation-change event. | Preserve existing financial fact identities, not a substitute for full stock analytics; validate event version/name against actual consumers. |
| Analysis | current registry/worker/repository; existing Sales/Collections sources. | No direct Inventory SQL from Analysis. Future owner contract only after operational acceptance. Preserve already accepted Sales and Collections behavior. |
| Invoicing | no direct Inventory capability declared in its manifest; integrated through Sales/POS/Purchasing. | Finalizing an invoice must not imply a second stock movement. |

Manifest inventory references also need checking for naming drift (e.g. `inventory.issue` vs `inventory.issues`, reservation singular/plural and event names). Do not rename contracts/events based on manifest strings alone. Before changing a shared interface, inventory all implementations, DI registrations, callers, test doubles, workers, event consumers, seed paths, generated API and frontend clients. The inspected list is not an exhaustive caller graph. Include optional-module-disabled, read-only and entitlement combinations in local proof.

## 4. Confirmed implementation findings and specific closure

Severity is proposed by potential business impact, not evidence of an actual production incident. C/R labels distinguish observed behavior and its unverified consequences.

| ID | Priority / evidence | Finding at baseline | Required correction and proof |
|---|---|---|---|
| INV-01 | P0 C | `traceability-tab.tsx` 47–121 seeds lots/serials in component state and fabricates quantity, dates, product and location on creation. | Remove runtime fixtures; real scoped lists/detail/history; new lot with no receipt has zero stock; reload and second-session truth. |
| INV-02 | P0 C | `lot-detail-modal.tsx` 23,125,147–179 and `serial-detail-modal.tsx` 24,95,126 show sample PO, location or date. | Actual source lineage or explicit unavailable state, no fabricated trace. |
| INV-03 | P0 C | `transfers-tab.tsx` 45–70 starts `trf-seed-001` and updates local state after shipping. | Real owner list/detail incl pending, shipped, partially received, received; same state after refresh and across actors. |
| INV-04 | P0 C | `reservations-tab.tsx` 36–87 initializes `res-seed-001` and locally adds hardcoded variant/warehouse. | Read actual reservation allocation and source; release/cancel result from server. |
| INV-05 | P0 C | `adjustments-tab.tsx` 54–102 seeded rows including `ADJ-2026-004`; local lifecycle presentation. | Server-owned queue and actual approval/posting result; refresh and access tests. |
| INV-06 | P0 C | `opening-tab.tsx` 31–42 seeded opening history. | Read actual opening operations and evidence; no opening inferred from UI state. |
| INV-07 | P0 C/R | `issue-stock-modal.tsx` 40,85–88; `change-status-modal.tsx` 36,64–67 use fixed unit and fallback product UUID. | No fallback identity; strict required variant, effective unit and valid conversion; no request on missing identity. Test non-seeded tenant and alternate UOM. |
| INV-08 | P0 C/R | `transfer-modal.tsx` 39,86 and `post-opening-modal.tsx` 35,61 fixed UOM. | Same effective Catalog contract; selected entered unit, decimal precision and backend frozen conversion. |
| INV-09 | P0 C/R | `reserve-modal.tsx` 33,55 sends constant source document GUID rather than real selected source. | Manual reservations get a real owner identity, or link to actual source with authorization; independent requests remain independent. Never fake lineage. |
| INV-10 | P0 C/R | `receive-stock-modal.tsx` 45,93–94 and opening modal 37,67–68 hardcode SAR; cost payload tied to read-cost permission. | Derive valid currency and cost owner, separate permission to view/change cost, allow quantity worker to use authorized source without exposing cost. Verify two currencies and nonvaluated products. |
| INV-11 | P0 C/R | Receipt/issue/transfer/adjustment/status/opening/reservation UI generates idempotency key per submit, e.g. receipt 81 and issue 83. | Stable logical command identity retained through lost response/retry; server conflict on changed payload; no replay with newly minted intent. Include cross-module retry paths. |
| INV-12 | P0 C/R | `CreatePhysicalCountAsync` (`InventoryRepository.cs` 837–838) inserts all count rows with one `$4` GUID; schema `count_line` primary key `(tenant_id,id)`. | Reproduce with >=2 nonzero positions on canonical migrated DB. Unique ID per row, preserve position uniqueness and transaction rollback. Multi-position and 1000+ row count fixtures. |
| INV-13 | P1 C | `CreateTransferAsync` 1071–1105 accepts different locations in same warehouse initially, but SQL requires count of active warehouse IDs == 2. | Validate distinct required warehouses and distinct resolved positions; test one warehouse/two locations, same location rejection, inter-warehouse. |
| INV-14 | P0 R | `InventoryModuleExtensions.cs` 114–144 transfer/reservation/count actions mostly use entity-scoped `AccessAsync`; `WarehouseAccessAsync` exists for selected operations. | Explicit scope resolution of actual source/destination and stored object identity; reauthorize at transition. Verify source-only ship, destination-only receipt, entity manager, unrelated branch denial, cross-entity and revoked access. Check all read/detail/list routes. No claim of proven exploit. |
| INV-15 | P1 C/R | `GetBalancesAsync` 580–591 cap 500; `/balances` defaults 100; `overview-tab.tsx` 47–55 derives whole-looking KPIs from loaded rows. | Server aggregate with explicit complete denominator; keyset/paged details separate from totals; >500 rows including last-row critical alert. |
| INV-16 | P1 C/R | Balance and availability reads call `ExpireReservationsAsync` (583,596); caps 500. | Separate read path without mutation; deterministic treatment of due but unprocessed reservations and expiry worker lag; document distinction between reserved projection and actual eligibility. Do not double release. |
| INV-17 | P1 C/R | `GetBatchAvailabilityAsync` 592–612 handles one variant; adapter loops variants; `GetStockAsOfAsync` 727–738 truncates. | New bounded batched owner read with full aggregate, explicit cursor/coverage, no N+1. Preserve old consumer contract. |
| INV-18 | P0 R | POS calls Sales adapter; `SalesInventoryCapabilities.cs` 22–50 labels source `sales`; POS 1721–1724 passes converted quantity plus entered unit. | Verify no double conversion and correct source identity across POS/Sales; preserve historical unknown classification; no guessing from IDs or free text. Test case of 1 box = 12 base units, reserve/issue/return. |
| INV-19 | P0 R | `InventoryService` 180–190 purchase receipt and 172–177 generic receipt omit unit cost/currency; `MovementDraft.Validate` requires them for perpetual receipt/opening/return. | Exercise valued receiving and production output, owner-resolved immutable cost and currency, landed-cost/valuation policy boundaries. Do not silently zero-cost or bypass validation. |
| INV-20 | P0 R | `InventoryService.ReceiveReturnAsync` 264–273 delegates to `ReceiveAsync` (receipt movement), which may collapse return purpose. | Preserve true quantity movement plus explicit return source/purpose, cost attribution and original operation; distinguish physical return from credit-only event. |
| INV-21 | P1 C/R | `PostPhysicalCountAsync` 1001–1065 accepts Draft/Counting and posts variances directly; separate adjustment approval policy is applied by `AdjustAsync` 268–283. | Reconcile count approval rules and exception policy with canonical requirements. No accidental alternate path around required independent approval or cutoff; test ordinary/exception count, changes after count, concurrent movements. |
| INV-22 | P1 C | Count modal opens per-line editing and refetches on save; creation accepts mode only and same population selection in inspected SQL. | Dense inline keyboard/scanner entry, meaningful cycle count scope, true blind mode, save progress, batch validation, show only relevant differences. Prove large counts and physical count cutoff. |
| INV-23 | P1 R | `ValidateTraceabilityAsync` 1805–1815 rejects expired lots for all paths invoking it; routine reservation also rejects expired. | Verify expired stock can be quarantined/disposed by authorized flow, while normal sale/pick remains prohibited. Never relax expiry guard globally. |
| INV-24 | P1 C/R | `GetValuationAsync` 613–623 and total 668–677 sum values and select max currency; current cost state entity/variant. | Prove currency invariant or group currency/fail closed; reconcile ledger/valuation with date basis. Do not label estimated warehouse value as accounting value. |
| INV-25 | P1 C/R | `PurchasingRepository.cs` 193–201 populates expected supply date from order date for Manufacturing. | Validate actual promised delivery date ownership; show unknown when absent. Don't promise coverage based on order creation date. |
| INV-26 | P1 C | receipt/issue/transfer/count forms choose first warehouse, preset arbitrary quantity/date (`SAR`, UTC date, seed refs in some forms). | Resolve trusted workspace/task/default assignment, explicit choice if ambiguous, no fake source, business timezone/date and posting policy. |
| INV-27 | P1 C/R | Current frontend `inventory-flow.spec.ts` 289–516 mocks authentication/context and key API data. | Preserve slice tests, add separate unmocked real-stack lifecycle tests using genuine owner documents and actual database. |
| INV-28 | P1 R | Branch/warehouse labels, cost visibility, selection, action permissions and error distinctions require cross-screen review; hooks have permissive fallbacks if permission set absent. | Unknown authorization fails closed; prove no UI or API cost/source disclosure, no cross-context stale cache. |

Additional review queue, not confirmed defects: all transition paths and direct SQL owner consumers, transit reversal/cancel and partial receipts, lot/serial allocation by FEFO, date cutoff on count/status/transfer/reversal, count blind API fields, transfer and reservation history scope, batch rollback, policy race, projection rebuild, archived/suspended warehouse handling, ledger dimensions, historical labels and opening boundary, seed consistency. Expand findings with concrete source paths and failing oracles, not generic cleanup tickets.

## 5. Target operating model (D)

### 5.1 Actor responsibilities

- Warehouse operator: records actual physical receipt/pick/dispatch/receipt/count; cannot change commercial pricing, accounting cost policy or approve own restricted variance.
- Warehouse supervisor: handles exceptions, discrepancies, custody and operational priorities. Routine transactions do not need supervisor approval merely because a new document exists.
- Purchasing/Sales/Production/Service operator: creates or owns commercial/production demand or supply; sees fulfillment progress, never duplicates physical confirmation.
- Finance: owns valuation policy and explicit financial corrections; cost data not disclosed to ordinary warehouse users.
- Administrator: assigns scope/defaults and approved policy, with audit. No privileged UI bypass.

Small companies may assign multiple compatible roles to one person within permitted policy. Separation of duties remains mandatory for locked/high-risk decisions where policy requires it. A configurable profile must not silently waive accounting, legal, security or custody obligations.

### 5.2 Daily journeys and effort targets

| Journey | Starting point | Human inputs / physical steps | Automatic effects and result |
|---|---|---|---|
| PO receipt | Work queue or PO link | Confirm actual quantities, exception reason, lot/serial when relevant; choose only unresolved location. | Validate remaining qty/source/quality, persist receipt and movement, update PO and valuation according to owner contract; one receipt identity, correct partial balance. |
| Sales dispatch | Authorized confirmed order / fulfillment queue | Scan/pick actual goods and confirm dispatched quantities; partial delivery allowed. | Resolve reservations and stock, consume correct source lines, update fulfillment; invoicing remains owner workflow. |
| POS | Checkout | Existing checkout steps only. | Inventory integration remains fast, no manual duplicate issue, recovery and idempotency unchanged. |
| Unlinked receipt/issue | Quick entry | Product/scan, actual quantity, reason and required location/lot/serial; cost only if independently necessary and permitted. | Resolve unit, date, context, allowed status/cost; reject unsafe or missing data. |
| Internal location move | Stock/location context | Select/scan destination, actual quantity, confirm once. | Validate source/destination and custody; paired signed legs; no revenue or consumption. |
| Warehouse transfer | Authorized stock task | Origin dispatch once, destination receipt once for in-transit; partial/damaged/missing recorded. | Transit tracking, quantity conservation, actual destination evidence. Instant only when policy and real custody justify it. |
| Reservation | Order/work task | No extra manual action for source-owned automatic reservation; manual exception chooses real source/quantity. | Enforce policy, exact allocation, release/expiry, consumption. |
| Count | Assigned warehouse/zone/cycle task | Scan/enter actual counts in one workspace, save progress; recount exceptions. | Capture snapshot, movement reconciliation, variance by position, authorized review/post, correct ledger. |
| Adjustment / damage / scrap | Discrepancy or actual event | Quantity and reason, supporting evidence if policy requires; no repeat data entry. | Evaluate risk and permissions; direct or pending approval; post only when valid. |
| Opening stock | Setup/migration workspace | Authorized import or line entry, reconciliation and explicit confirmation. | Freeze historical boundary and source; no routine duplicate opening. |
| Lot/serial lookup | Barcode or search | Identifier only. | Actual stock/location, expiry, movements and authorized links. No invented details. |

Use the existing platform primitives, Catalog picker, Money/Quantity/Date display, localization, shell context and authorization. No independent scanner database, approval engine, or generic workflow product. Reuse existing task/notification mechanisms only where verified appropriate.

## 6. Exception-based controls (D)

Default path is automatic validation, not automatic confirmation of an unobserved physical event. Decision classes:

1. **Direct:** authorized and source-matched, within policy, known product/UOM/scope, valid dates/status, stock and valuation invariants satisfied. Record action and audit.
2. **Review:** permissible exception with explicit reason, authorized approver and immutable evidence; e.g. above tolerance receipt discrepancy, material count adjustment, restricted stock disposition. Show approver only cases relevant to scope. After approval, system may post as part of the same validated transaction where the approved policy permits; revalidate balance, scope, period, version and policy at posting. Keep separate post action where separation of duties requires it.
3. **Reject:** cross-scope, invalid/unknown product, illegal negative quantity, closed period, unauthorized override, duplicate mismatch, forbidden expiry/serial state. No UI override and no hidden bypass.

The existing `InventoryPolicyView` supports `DirectConfirm/ApprovalRequired`, `SeparationOfDuties`, `OperationalCutoffDate`, version. Extend existing owner policy only if needed; preserve existing modes and behavior by default. Target thresholds are configurable per legal entity and risk/operation, currency-aware and versioned. Do not choose arbitrary monetary tolerances; if none configured, use conservative existing policy. Reason codes, cumulative repeated variance and anti-splitting controls prevent evasion. No single generic approval status for unrelated workflows. Approval snapshots capture who, what, when, source versions, reason and applicable policy. Revoked authorization cannot be used from stale browser state. Notifications are actionable, deduplicated, and scoped. Approval is not a replacement for source/custody confirmation.

## 7. UI specification (D)

### Navigation and layouts

Use existing Inventory navigation registry and release gates, not a second Inventory app. Target entry points: **نظرة عامة / Overview**, **الاستلام والتسليم / Receiving & Dispatch**, **الأرصدة والحركات / Stock & Movements**, **التحويلات / Transfers**, **الجرد والتسويات / Counts & Adjustments**, **التشغيلات والأرقام المسلسلة / Lots & Serials**, and authorized **إعدادات المخزون / Inventory Settings** and **تقييم المخزون / Inventory Valuation**. Exact grouping follows existing task-oriented navigation after role/use-frequency validation. Avoid duplicate paths representing the same task. Preserve old URLs/bookmarks or documented redirects.

Home is work-oriented: pending receipt/dispatch/transfer/count tasks and exceptions with full authorized server counts, quick actions, and links to the actual owner document. Do not compute whole-company totals from a page of stock. No charts solely for decoration. Different roles see relevant actions and no forbidden data. Current company/branch inherited from shell; warehouse auto only when unique or trusted task/default assignment, otherwise ask. Never choose first array row as business default.

### Desktop receiving wireframe (illustrative)

```
استلام بضاعة | PO-1025               المخزن الرئيسي · اليوم
المورد: شركة النور                  المتبقي للاستلام: 3 أصناف
[مسح باركود / البحث عن صنف]
الصنف              المطلوب       المستلم الآن       المتبقي
عبوات تغليف          100             [100]              0
كراتين شحن            50              [45]              5
أكياس تعبئة          200             [200]              0
[تفاصيل التشغيلات عند الحاجة]        فرق: 5 وحدات لم تصل
[حفظ مسودة عند الحاجة]                         [تأكيد الاستلام]
```

Numbers are sample UX content only. Do not pre-confirm received quantities from an order. An explicit “استلام كامل الكمية” can populate them when the operator confirms the physical fact. Default blank/zero for unverified counts; a scanner can accumulate real quantities. Partial receipt retains open remainder unless owner-authorized close-short. Do not require an approval for ordinary partial receipt within approved policy. Show what will actually happen before committing only where useful; no repeated generic confirmation modal.

### Mobile and keyboard workflow

Mobile opens directly to assigned task or scanner/search, with the entity/branch/warehouse summary visible, editable quantity, next item and a sticky primary action. No mandatory camera access (keyboard wedge/manual lookup alternative). A serial/lot scan resolves only authorized actual identities. Preserve focus after scan/save; avoid per-row dialogs for ordinary count/receipt. Accessible labels, RTL direction and LTR English navigation, keyboard flow, status announcements, no document-level overflow at 390px; validate tablet and desktop widths. Dense tables may use controlled local scroll or responsive cards without hiding actionable information.

### Field necessity matrix

| Field | Source / visibility |
|---|---|
| Tenant/entity | Authenticated context; never editable on ordinary transaction. |
| Branch | Authorized workspace/task context; only meaningful scope change through governed shell. |
| Warehouse/location | Source document or trusted assignment; select only if multiple eligible unresolved; location hidden in WarehouseOnly. |
| Product | Source line, barcode, or approved picker; never fixed fallback. |
| Entered UOM | Source or selected effective Catalog unit; show only meaningful alternate units; base quantity internal. |
| Quantity | Actual human input/scan; cannot assume physical receipt/dispatch/count from expected. |
| Date | Server/business-local date; historical entry only permitted when legitimate; posting date derived by finance policy, not duplicate input. |
| Currency / cost | FinanceBase/owner document/frozen valuation; only separately authorized financial entry or view where genuinely needed. |
| Lot/serial | Required only for tracking profile, auto from scanned/allocated identity where safe. |
| Reason | Required for correction/exception; unnecessary on ordinary matched transaction. |
| Source document | Trusted context/owner link; actual manual operation identity, not raw GUID textbox or fake reference. |
| Operation ID/key/sequence/version | Internal, never displayed as business label. Display document number and timestamps. |

Errors: field-level and actionable; distinguish no results, no permission, loading, stale/partial, failed resource retrieval, uncertain submission and confirmed success. A network failure after submit must offer status recovery, not a new blind submit. Lists reload canonical state after mutations; no fabricated client rows or money. Preserve drafts through recoverable errors under existing platform storage rules. No optimistic final financial or stock state.

## 8. Architecture and implementation location (D)

| Work package | Owner / code location | Design constraints |
|---|---|---|
| Authoritative read models | Inventory `Repositories/`, `Services/`, `DTOs/`, `Controllers/` | Scoped server lists/details/aggregates for transfers, reservations, adjustments, opening, lots, serials, count, tasks; stable cursor and complete counts; query plans. Add only missing owner capabilities. |
| Quantity/traceability/custody | InventoryRepository, domain invariants and existing transaction coordinator | Correct proven defects, preserve immutable entries and frozen conversions; per-command idempotency, transactional stock projection and outbox. |
| Cross-module workflow adapters | `Shared/Contracts/*Inventory*`, Inventory adapters and owning Sales/POS/Purchasing/Manufacturing/Quality/Service/Projects/Assets code | Versioned additive fields/adapters; no breaking behavior without coordinated consumer migration. Source identity document + line + purpose, actual movement reference, original/reversal link. |
| Batch business operations | Inventory plus owning document service | One logical multi-line operation, stable header/line intent keys. Reuse existing single-line primitives safely; atomic when business contract requires all-or-nothing, explicit recoverable per-line state for allowed partial semantics. Never report whole success on partial failure. |
| Scope and policy | Existing authorization/lifecycle and inventory policy owner | Resolve actual entity/warehouse/branch from stored resource. Check on create, transition, list/read, replay, history, evidence. Branchless resources require entity-level scope. |
| Frontend | `frontend/modules/inventory/` pages/features/hooks/services/i18n; shared shell/registry only for shared fixes | Server-state owner TanStack Query, context keys, actual API. Avoid parallel legacy and new fake screens. Existing skills and design system. |
| Migration | `backend/DbMigrator/Database/bootstrap/` | Forward-only canonical migration, checksum order and existing-schema upgrade; no changing applied files or deleting volumes. Backfill only provable data; mark unknown explicitly. |
| Evidence and tests | `backend/Tests/Modules/*`, architecture/security, `frontend/tests/e2e/`, existing performance runner | Independent oracles and real local environments, no mock acceptance substitution, no threshold weakening. |

Avoid premature global framework changes, separate message broker, Redis, replica or second inventory ledger. Inventory read model for operations is distinct from future Analysis snapshot contract. Keep all current consumers functioning while introducing new interfaces. Review canonical Module 13 and affected packs (05,06,09,11,14,15,16,20,22,23,24,26,27,28) against actual behavior; record exact conflicts before implementation. Canonical governance remains in root AGENTS, backend/AGENTS and frontend/AGENTS, PRODUCT_ENGINEERING_PRINCIPLES and existing architect skills.

## 9. Independent acceptance matrix — required local proof

The following tests are proposed executable oracles, not passed results. Run baseline first on a disposable database to distinguish pre-existing defects, then the exact changed source on fresh install and forward-upgraded schema. Use normal `erp_app` runtime and separately authorized admin for test setup. No relaxing RLS or replacing the user's database. Existing test suites remain mandatory for affected owner modules.

| ID | Scenario | Independent expected outcome |
|---|---|---|
| T01 | Receipt 100, issue 30, reserve 20 (same variant/base unit) | On-hand 70; reserved 20; free 50. Reservation release free 70, on-hand unchanged. |
| T02 | Receive 1 carton of 12 units, reserve/issue via alternate UOM | Exactly 12 base units, not 144; frozen factor, correct remaining quantity. Repeat separately Sales/POS/Purchasing/Manufacturing. |
| T03 | Submit receipt and lose response, retry exact intent | Same operation and movement; no new balance or ledger change. Changed payload same key conflict. |
| T04 | Two concurrent issues 8 from free 10 with disallow policy | Exactly one can complete, remaining 2, no duplicate or negative; other explicit failure. |
| T05 | Valued FIFO receipts 10@5 then 10@7; issue 12 | Issue cost 64; remaining 8, carrying value 56; exact ledger. |
| T06 | Moving average receipts 10@5 + 10@7; issue 12 | Average 6, issue value 72, remaining carrying value 48. |
| T07 | Nonvaluated and service items | Nonvaluated quantity with no fabricated zero financial value; service not stock tracked. |
| T08 | 10 units from A to B instant | A -10, B +10, entity total unchanged; no consumption, no duplicate valuation. |
| T09 | Same warehouse distinct locations | Allowed paired legs and total unchanged; identical resolved position rejected. |
| T10 | Ship 10, receive 6, then 4 | Transit 10→4→0; destination +6→+10; no double movement on replay. |
| T11 | Destination shortage/damage and retry | Retain real outstanding custody or approved disposition; do not auto-receive missing stock. |
| T12 | Quality hold 15 of 100 then release 5 | Total 100 throughout; free 85 then 90 assuming no reservations/other restrictions. |
| T13 | Expired lot with stock, authorized scrap | Normal pick denied; controlled disposition changes actual quantity, evidence retained; no universal expiry bypass. |
| T14 | Create lot/serial without receipt | No on-hand inventory; actual dates/identity, no fabricated purchase document. |
| T15 | Serial receive and dispatch | One unit, one active position, duplicate serial/over-quantity rejected, actual transition history. |
| T16 | 2+ positions in warehouse count | Unique count-line IDs, complete snapshot; no PK collision. |
| T17 | Snapshot 20, issue 3 before count, count 16 | Expected at observation 17, variance -1; later movements preserved. |
| T18 | Blind count user | Expected quantities not disclosed until authorized review, including API/cache. |
| T19 | Count/adjustment above approved threshold | Independent review when mandated, no alternate endpoint bypass, no self-approval if separation required. |
| T20 | Routine authorized count with zero variance | No adjustment movement; completed count audit. |
| T21 | Adjustment approval and posting race | Revalidation of actor/scope/version/policy/period; one posting, no stale approval. |
| T22 | Cancelled/expired reservation during read | Read model does not write; expiry worker transitions exactly once; free stock consistent with defined effective state and lag. |
| T23 | More than 500 balances, critical item after first page | Complete aggregate/counts, paged details, critical item not silently omitted. |
| T24 | Warehouse/branch scope | User sees only authorized stock; origin can ship and destination can receive only if entitled; unrelated scope denied for reads and writes. |
| T25 | Cost-restricted warehouse user | Can do authorized physical task without seeing cost in API, screen, history, evidence/export; cost mutation unauthorized. |
| T26 | Cross-tenant/entity IDs and revoked access | Fail closed on create/read/transition/replay, no leakage. |
| T27 | Partial sales fulfillment and return | Actual issued/returned quantities only; remaining order correct, credit-only return no extra physical receipt. |
| T28 | POS cash/card/anonymous/named/offline recovery | Existing supported scenarios remain correct, stock moves once, checkout latency within retained gate. |
| T29 | PO partial receipt/return, quality hold | Owner remaining qty correct, inventory effect once, financial credit not stock recognition. |
| T30 | Valued PO receipt and valued manufacturing output | Owner cost/currency valid, immutable valuation and ledger reconcile; no zero fabrication. |
| T31 | Production issue/return/output and service parts | Independent source lineage, correct UOM/quantities and cost; no duplicate order completion. |
| T32 | Project consumption + reversal, asset candidate | Project cost effect once; candidate not second issue; actual owner event identity. |
| T33 | Reversal across periods | Original retained, compensating signed entries at proper time; financial cutoff and valuation accurate. |
| T34 | Existing mixed units/currencies | No meaningless sum of units or cross-currency values; known/unknown separate. |
| T35 | API read failure vs truly empty | Visible distinct error and retry; no false zero or demo data. |
| T36 | Reload / second user / restart | Real lists/summary/history reflect server truth, not local state. |
| T37 | Simple warehouse and complex location profiles | Minimal fields vs relevant advanced fields, same backend invariants. |
| T38 | 20-line receipt/issue/transfer | No repeat source data, stable intent; all-or-nothing or explicitly recoverable partial result per owner contract. |
| T39 | Batch failure middle line, broker redelivery | Correct transaction/recovery boundaries, audit and no double stock/ledger. |
| T40 | Count 1000+ positions, simultaneous movement | Complete pagination and safe progress; no lost updates; timing/locking measured. |
| T41 | Fresh canonical migration and upgrade | Same invariants; seed integrity, checksums, RLS, no destructive data reset. |
| T42 | Existing Sales and Collections analyses | Retain accepted 2,200 EGP Sales and 622,815 / 30,550 / 592,265 EGP Collections oracles in independent fixtures. |
| T43 | Existing downstream contracts and disabled optional module | All affected consumer tests pass; graceful supported absence, no unauthorized route. |
| T44 | AR/EN desktop and mobile, scanner/keyboard | Every workflow usable, market wording, no mixed-language navigation, focus and full result states. |
| T45 | Interrupted local session / lost connection during task | Durable work state, retry/status recovery, no false success. |
| T46 | Real operating effort | Record inputs, clicks, re-entry, confirmations and time for 1/20/100 lines against baseline. Routine source-linked work has zero repeated known fields and no redundant approvals. |
| T47 | Stock projection and ledger reconciliation | Independent signed movement sum equals position balances; valued entries reconcile to correct control balance with date/currency alignment. |
| T48 | Concurrent operational + analytical read | Read-only snapshot, no expiry writes, no blocking regression on POS/receipt/issue; bounded query and explicit coverage. |

Real-stack acceptance requires actual source-owner documents, PostgreSQL, API, worker where relevant and browser without mocking financial/authentication outcomes. Do not count existing mocked `inventory-flow.spec.ts` as proof. Include unit and PostgreSQL fixtures, owner module regressions, architecture/security, frontend localization/typecheck/API drift/build/release, real mobile/desktop captures and a manifest of verified SHA/run IDs/logs. Separate intentionally simulated network-error UI test from genuine financial workflow.

## 10. Performance and rollout

No claim of capacity can be made from source review. Capture local baseline before modification with existing performance harness on disposable data. Keep all established gates (including Invoicing 300ms finalization where applicable). Suggested scale matrix: 1/20/100-line document, 500/5k/50k stock positions, 1/10k/100k movement facts, 1/4/16 concurrent actors if safe, mixed POS/warehouse operations. These are proposed workload shapes, not capacity promises or approved p95 limits. Measure p50/p95/p99, throughput, failures, DB round trips, EXPLAIN ANALYZE BUFFERS, lock/transaction/pool pressure, query pagination and memory. Use repeated comparable runs with documented hardware, seed, warmup and actual source SHA. Optimize measured bottlenecks, not by weakening controls, changing test denominator, or adding speculative infrastructure. Establish baseline and reconcile existing canonical performance targets before freezing new gates. No production rollout or production certification from local proof.

Release through existing entitlement/lifecycle and versioned contracts. Keep existing supported routes and operations until replacement proven. New read models are additive; write behavior changes staged internally with explicit compatibility tests. No feature flag as substitute for correct authorization. Forward schema migration and non-destructive rollback/disable plan; immutable historical movements/valuations are never deleted to roll back. Rehearse with local clone before deployment decision.

## 11. Work ordering and stop conditions

This is one integrated operational improvement scope, not a series of unrelated user-facing repair tickets. Internal sequence:

1. Freeze baseline and complete local source/caller/consumer inventory, run current suites, reproduce confirmed high-priority findings and isolate risk probes. Review full canonical packs and resolve locked conflicts through existing governance. Measure actual operator effort and latency. Record exact evidence, not hypothetical pass.
2. Close real-data/read-model, identity/UOM, idempotency, count, scope and valuation blockers in the owning code. Preserve current consumers. Add regression fixtures before changing business semantics.
3. Implement target low-touch journeys on actual owner tasks and authoritative APIs. Batch safely, remove duplicated inputs, maintain physical confirmation and exception policy. Complete all touched operational and financial contracts, not only new UI.
4. Integrated acceptance: all dependent modules, fresh/upgraded DB, real user journeys, independent financial oracles, performance and security. Correct confirmed failures in the same mission. Independent review before human acceptance.
5. Only after operational readiness: Inventory Analysis design freeze using verified read sources, full-population denominators, read-only snapshot and policy semantics. A future analytics implementation must not be used as the mechanism to repair the underlying operational workflow.

No new approval engine, broad WMS rewrite, automatic purchasing, auto-posting physical facts, new accounting policy, production deployment, or unconditional threshold changes are authorized by this study. Do not conflate engineering acceptance with Product Owner approval. Decisions that materially change accounting recognition or locked custody/security requirements require the exact canonical reference and appropriate approval; other implementation work continues independently.

## 12. What is complete and what is not

**Delivered now:** concrete static findings INV-01–28, source/consumer map, retained domain invariants, proposed low-touch UX and exception model, file/owner implementation boundaries, independent T01–48 acceptance matrix and performance/rollout approach. The highest priority source-confirmed gaps are not merely aesthetic: seeded live UI data, hardcoded IDs/currency/source, unstable retry keys, count-line identity and incomplete stock indicators.

**Not yet verified:** complete symbol/call-site graph, full canonical pack reconciliation for every affected module, actual local data population and migration state, runtime reproduction, role/permission behavior, measured latency and user effort, actual final screenshots, exact allowable threshold policy and historical provenance. No local credentials, database, API/worker or browser execution is available to this review. The source review must not be advertised as a final runtime-validated build specification. The proposed design decisions are explicit and open to correction where evidence or locked requirements differ. No code or tracked governance was modified. Local validation is a bounded technical evidence task, not a request that the Product Owner manage routine engineering.
