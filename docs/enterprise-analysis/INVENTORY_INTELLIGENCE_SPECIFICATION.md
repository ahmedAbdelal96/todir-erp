# Inventory Intelligence — Focused Per-Analysis Specification

```yaml
spec_id: AN-INVENTORY-01
status: ImplementedLocallyPendingAcceptanceClosure
version: 1
owner_module: analysis
analysis_code: inventory-intelligence
label_ar: تحليل المخزون
label_en: Inventory Intelligence
intended_user_roles: [warehouse-manager, purchasing-officer, sales-manager, production-manager, finance-manager, business-owner]
primary_decision_question: What inventory exception should an authorized manager review now, and what source facts support it?
measurable_business_outcome: Users locate supported stock, expiry, custody and movement exceptions without exporting or manually reconciling unrelated ledgers.
supported_legal_entities: trusted current legal-entity access
supported_branch_scope: selected authorized branch only when the owner contract can prove warehouse mapping; otherwise entity scope only
source_owner_contract_versions: [inventory-intelligence-read-v1]
output_schema_version: 1
engine_version: 1
```

## A. Business scope and definitions

The workspace is decision support for warehouse and business managers. It distinguishes available stock from physical and restricted stock, highlights supported custody and movement exceptions, and links only to existing authorized workflows. It does not reserve, transfer, purchase, adjust, approve, issue, post valuation, infer fraud, or predict an arrival date. No recommendation is correct where its mandatory source population is incomplete or the underlying state is unknown.

## B. Filters and period semantics

| Field | Type | Required/default | Scope and validation |
|---|---|---|---|
| Legal entity | UUID | Required; inherited trusted workspace context | Server authorizes; a request cannot widen access |
| Warehouse | UUID | Optional; all warehouses only within effective authorization | Owner validates entity/branch membership; unauthorized selection is denied |
| Activity from/to | Date | Required for movement/consumption metrics; one explicit bounded interval | Inclusive business dates; does not reconstruct historical stock |
| As-of | Date | Current snapshot for stock and valuation | Earlier dates are not accepted as historical stock snapshots |
| Product search | Presentation filter | Optional, local to a saved result | Never starts extraction |
| Currency | ISO code | No default mixing | Metrics remain separated per source currency |

## C. Owner contract and source truth

Inventory owns balance, reservations, stock status, lot expiry, negative-stock conditions, immutable movements, valuation and posted value-only corrections. Analysis reads them only through `IInventoryIntelligenceReadCapability`, a read-only owner session using repeatable read, tenant RLS, bounded keyset pages, and explicit completeness. Current balance/valuation and period movement facts are separate temporal populations. Purchasing, Sales/POS and Manufacturing facts are included only through their own typed owner contracts; unavailable owners remain unavailable, never zero-filled.

POS completed checkouts are immediate fulfilled sales: their stock consumption is represented by Inventory-owned issue movements and their sale facts are not open future demand. They must not be added again as outstanding demand. POS demand is therefore not an independent shortage input unless POS later introduces a distinct, owner-confirmed unfulfilled commitment contract.

## D. Metric truth table

| Metric | Population/formula | Suppression |
|---|---|---|
| Physical quantity | Sum signed/current on-hand by product, warehouse, stock status, lot and currency-independent base UOM | Incomplete owner population |
| Reserved/free | Active allocated reservation quantity; free is eligible available on-hand less the represented active reservation exactly once | Reservation coverage not proven |
| Restricted quantity | Separate status totals for QualityHold, Quarantine, Damaged, ReturnsInspection, Blocked, ScrapPending and InTransit | Never include restricted stock in free quantity |
| Expired positive stock | Positive balance on a lot with expiry before current as-of date | Zero/non-positive stock creates no exposure |
| Negative-stock incidents | Active owner-recorded negative conditions | No inference of misconduct |
| Economic movement | Owner movement facts by source and movement type; exclude internal transfer pairs and status-only changes | No historical unit aging claim |
| Carrying value | Inventory-owned current `cost_state` plus posted value corrections; separate currency and entity/product scope | No currency conversion, warehouse allocation, or zero for non-valuated stock |
| Days coverage | Eligible observed economic consumption per day; available quantity divided by positive observed rate | No history, incomplete history, or zero denominator => unknown |
| Demand/supply | Only confirmed supported Sales/Manufacturing/Purchasing owner facts; compare outstanding demand after associated reservations once | Unsupported source => unavailable, no shortage/procurement assertion |

## E. Recommendation rules

Versioned deterministic review rules: `shortage.review`, `purchase.need.review`, `purchase.duplicate.review`, `redistribution.review`, `nonmoving.capital.review`, `expiry.review`, `restricted.stock.review`, `transfer.custody.review`, `reservation.review`, `adjustment.pattern.review`. Each requires a complete source population relevant to that rule, uses explicit configured/selected horizons (not hidden universal policy), attaches canonical owner evidence, names responsible function and existing route, and has positive, negative and no-action cases. Values are observed exposure, never guaranteed savings. No rule executes an ERP command. Unsupported source coverage suppresses only dependent rules.

## F. UX states

Arabic-first workspace, English parity, RTL/LTR. Show saved successful result first, current scope, last successful execution, highest priority exceptions, then details and saved history. Explicit Refresh is the only computation action. Visit, navigation, reload, and presentation filtering make no run request. Preserve old result during refresh and after failed/cancelled runs. Distinguish no saved result, no data, partial source, unavailable source, queued/running, failed/cancelled, stale and completed. Product direction and business scope are delegated by the Product Owner; visual evidence remains local and does not fabricate human approval.

## G. Security and privacy

Definition-specific read/run/history/result/evidence/recommendation/review permissions. Independently gate valuation facts. Revalidate current tenant, entity, branch/warehouse and owner access on run, worker extraction, result, evidence, recommendation and review. No generic Analysis fallback grants this definition. Clear frontend sensitive cache on scope/permission change. Persist only opaque source references and privacy-minimal labels.

## H. Operations

Bounded set-based owner reads, stable cursors, max page size 500, cancellation, existing Analysis worker controls, no N+1, no browser fact downloads. Optional owner outage produces explicit partial/unavailable coverage. No new service, queue, cache, or capacity claim.

## I. Independent acceptance oracles

1. 100 physical units = 60 eligible free + 20 reserved + 15 QualityHold + 5 Damaged.
2. Demand 80 includes reservation 50; free 10 => uncovered demand 20, not 70.
3. Redistribution candidate <= both transferable source surplus and supported destination need.
4. PO without promised date remains undated.
5. Transfers/returns/reversals/status changes do not become economic consumption.
6. Carrying value 20 EGP + posted correction 1.25 EGP = 21.25 EGP, quantity unchanged.
7. Positive expired-lot quantity is flagged; zero-stock expired lot is not.
8. Unknown value, source outage, unsupported date or absent optional source never becomes zero or a recommendation.
9. Real API/browser: visit/reload/navigation/presentation filtering produce no jobs; explicit refresh produces one durable run; concurrent duplicate intent is deduplicated; old result survives active/failed refresh; publication is atomic and history immutable; scope/permission revocation prevents disclosure.

## J. Release

No historical FX, historical stock reconstruction, automatic business action, or production capacity certification. Reuse shared Analysis schema and lifecycle. Any future formula change increments definition/engine version. Human Product/Operational acceptance remains a separate gate.

Implementation and verification are recorded in [Inventory Intelligence local acceptance](evidence/inventory-intelligence-20261215/acceptance.md). Real owner operations prove the 21.25 EGP value oracle and issue/transfer/return/reversal classification for supported operations. Failed and cancelled refreshes preserve the prior result; revocation and warehouse switching were verified. Optional owner timeouts were tested with injected faults. Valued Sales returns still require an owner cost-allocation contract; the return fixture used a non-valuated product. POS completed sales are represented through Inventory issues, not duplicated as outstanding demand.
