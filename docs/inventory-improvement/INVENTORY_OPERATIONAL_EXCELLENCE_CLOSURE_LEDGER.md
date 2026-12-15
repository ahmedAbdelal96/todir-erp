# Inventory Operational Excellence — Individual Closure Ledger

Status: `READY_FOR_EXPLICIT_OPERATIONAL_ACCEPTANCE` — 109 PASS; IN29 and IN33
are separately governed deferrals; IN35 requires human acceptance. No module
completion or production certification is claimed.

## Current ledger reconciliation — 2026-12-15

The 112 individual rows reconcile to 109 PASS, IN29 `OWNER-APPROVED DEFERRED`
(approved non-blocking capability), IN33 `OWNER-APPROVED DEFERRED`
(extended capacity), and IN35 `OWNER ACCEPTANCE REQUIRED`. Every PASS row
retains its concrete evidence and tested source identity. No PARTIAL or NOT RUN
engineering rows remain. The accepted Inventory Intelligence change at
`6817dd3d9a3d70229b3f64f15c2c782db38a9c2d` is recorded separately and does not
stand in for operational acceptance. Human handling-time observation remains
distinct from automated UI measurements.

## Accelerated acceptance continuation — current, 2026-12-14

### Final bounded acceptance close — 2026-12-14

After the preceding accepted 104 PASS / 5 PARTIAL checkpoint, all five exact
remaining executable rows now have evidence. The engineering ledger is 109 PASS
/ 0 PARTIAL / 1 OWNER-APPROVED DEFERRED among 110 engineering rows. The
disposable PostgreSQL Playwright batch `inv-final-five-row-closure-20261214`
applied 345 ordered scripts from 31 manifests plus Development Seed, ran two
real-browser cases, and removed its owned container and bind directory. Both
tests passed: receipt/issue exact replay plus one/multi-line receipt recovery,
and Enter-key barcode scan lost-response replay. The receipt/issue test
independently checked persisted date fields, purpose, stock/value/fact/journal
effects and unchanged counts on replay. The scan test checked one committed
quantity increment after replay. Tracing was enabled; the recovered screen
frames were inspected. Test files and trace bundles remain in ignored local
test output and are not claimed as published screenshots.

Frontend format unit tests passed 11/11, root/frontend TypeScript passed,
frontend boundary/fixture/localization gates passed, Vite production build
passed (existing large-chunk advisory), API contract/drift gates passed, and
the rebuilt Debug API compiled with 0 warnings/errors. POS repeated-read test
`RepresentativeCatalogAndReportReadsStayBoundedUnderRepeatedRuntimeLoad`
passed 1/1 after adding its valid signed disposable POS entitlement; existing
POS workflow and source-lineage evidence remains bound to its prior run.
IN29 is a separate governed deferral, extended-capacity certification remains
Product Owner-deferred, and IN35 remains a human operational gate. No
`MODULE COMPLETE` or production-certification claim is made.

The five row dispositions are recorded in their canonical individual rows
below; prior summaries remain historical evidence, not a second acceptance
matrix. The Product Owner's small fixture sizes remain test inputs only and
impose no production limits.

The following accumulated checkpoint notes are historical. In particular,
their 104 PASS / 5 PARTIAL count predates the final five-row closure above;
the canonical individual rows below carry the current dispositions.

- Platform entitlement/fresh-tenant lifecycle is verified at the bounded
  scope recorded below; exact persistence-race tests passed 5/5 across two
  disposable PostgreSQL runs. Inventory API authorization passed 5/5, and
  prior real-stack reservation recovery passed 1/1.
- Fresh-tenant Catalog→Ledger→Inventory initialization and alternate-UOM
  receipt are now independently proven end to end: test
  `FreshTenantModuleActivationReplaysAfterHostRestartAndHonorsEntitlementRevocation`
  passed 1/1 in disposable run `inv-uom-final-20261214` after 345 ordered
  scripts / 31 manifests + Development Seed. It creates the tenant's count
  units and product through Catalog APIs, initializes Ledger and an Inventory
  profile/warehouse, then persists 3 cartons × factor 12 = 36 base units.
  PostgreSQL verifies the entered UOM, factor snapshot, quantity, and balance.
  The disposable runner removed its owned container and bind directory.
- T25 cost-disclosure acceptance now combines the existing passing backend
  unauthorized value-correction test (`inventory-final-d14-read-auth-retry-20261213.trx`)
  with fresh browser run `inventory-t25-cost-export-20261214`, which passed
  1/1 after 342 ordered scripts / 29 manifests + Development Seed. A
  cost-restricted clerk completed a one-unit receipt: one movement and +1
  available quantity persisted; the UI and receipt response exposed no cost;
  history and balance CSVs contained quantity/source fields only; valuation
  read and export returned 403. The Arabic posted-result screenshot was
  inspected at
  `artifacts/inventory-implementation-20261208/screenshots/cost-restricted-receipt-no-cost-fields-ar.png`.
  Disposable container and owned bind directory cleanup were verified.
- Frontend typecheck passed after the final test edit, and focused navigation
  tests passed 21/21, including platform settings operational access while
  still requiring `platform.settings.read`.
- The ledger now has **104 PASS / 5 PARTIAL / 1 OWNER-APPROVED DEFERRED** among
  110 engineering rows. Remaining executable PARTIAL rows: INV-26, INV-28,
  T28, T44 and IN09. IN33's extended capacity certification is explicitly
  owner-deferred and is not reported as passed. IN29 remains separately
  governed/deferred and IN35 remains human operational acceptance. Overall
  status is `NOT_COMPLETE`.
- T48 now passes the bounded concurrent-read oracle across POS checkout,
  Inventory receipt and Inventory issue. In fresh disposable run
  `inv-inv17-t48-final-retry-20261214`, `ConcurrentBalanceHistoryReadsRemainConsistentDuringReceiptsAndIssuesWithoutReadSideEffects`
  and `MultiVariantAvailabilityPagesPreserveCoverageAndAggregateEachVariantOnce`
  passed 2/2 after 345 ordered scripts / 31 manifests + Development Seed.
  Six issue commands and two receipts overlapped twelve balance/summary/history
  reads; final stock was independently 20 - 6 + 2 = 16, with exactly eight
  operations/movements/outbox entries and no read side effects. The batch
  availability oracle covered four Catalog variants (three with one unit,
  one with no balance), paged 2 + 1 rows, preserved each Catalog base UOM, and
  verified Sales receives the grouped results. The initial hard-coded EA test
  expectation failed against the valid KG Catalog fixture; it was replaced by
  independent expected UOMs read from Catalog, then the final 2/2 rerun passed.
  TRX: `backend/Tests/Modules/Inventory/TestResults/inventory-inv17-t48-final-retry-20261214.trx`.
- The Sales/POS same-serial race was extended with four real API reader sets
  (balance, history, summary) released concurrently with two cash checkout
  requests. It passed 1/1 in `inv-t48-pos-read-final-20261214` after 345
  ordered scripts / 31 manifests + Development Seed. Exactly one sale/issue
  won; concurrent reads completed and saw only server stock states 0 or 1.
  The test provisions a narrowly scoped signed `inventory` + `pos` entitlement
  in its disposable fixture because Development Seed's placeholder signature
  is intentionally unverifiable; the verifier remains strict. An initial
  attempt before this fixture setup was denied 403 at the first POS register
  read and performed no checkout. TRX:
  `backend/Tests/Integration/TestResults/inventory-t48-pos-read-final-20261214.trx`.
- INV-17 is now PASS for the required bounded batch path: Sales no longer loops
  one Inventory read per product. The new owner capability batches Catalog
  UOM resolution and reads grouped stock once per bounded page, with explicit
  cursor and covered-variant reporting. Its 3+1 variant/2-page oracle passed.
  INV-27 is PASS using the accumulated unmocked real PostgreSQL/API/Chromium
  journeys and distinct Sales, POS, Purchasing, Manufacturing, Service,
  Projects, Quality and Fixed Assets owner fixtures; no mock financial source
  was used. IN31 is PASS for bounded paging/export: 30 persisted movements
  streamed across two 25-row pages, full population preserved, and the
  accepted indexed stock-history query plan remains recorded in T46/IN33.
  IN34 is PASS for the published supported recovery paths: projection mismatch
  and missing-row repair with reservation preservation, D14 current-value
  correction, transfer custody/replay/revocation, opening-batch retry,
  Worker redelivery, Ledger rollback/RLS, and supported projection rebuild are
  all executable and individually evidenced. Historical-cost restatement is
  not part of the approved correction policy.
- Current engineering disposition is **104 PASS / 5 PARTIAL / 1 OWNER-APPROVED
  DEFERRED**. Remaining
  gaps are business-timezone/default behavior outside the proven receipt flow
  (INV-26), direct Inventory context-switch cache acceptance (INV-28), POS
  checkout latency (T28), the broader scanner keyboard/focus UX matrix (T44),
  the complete issue-purpose matrix (IN09), and Product Owner-deferred
  extended capacity certification (IN33). IN29 is separately governed/deferred
  and IN35 remains human operational acceptance. Overall status remains
  `NOT_COMPLETE`.

## Accelerated closure update — 2026-12-13

This update follows the Product Owner's smaller-fixture directive. The work
started from `249877aed3ffbb9207d500007cb7105d01e15c5e`; prior accepted rows
and their evidence remain preserved. Two disposable databases each applied
the canonical 339 ordered migration scripts / 29 manifests and Development
Seed; the runner removed its exact containers and bind data afterward.

- `PurchasingSupplyLeavesPromiseUnknownAndPreservesSourceIdentity` passed
  1/1. An approved PO with no supplier promise remains undated in Manufacturing
  supply, retains PO/line identity and remaining quantity, and does not infer a
  promise from the PO order date. This closes INV-25 for its documented
  unknown-promise oracle.
- `receipt location entry follows each warehouse tracking mode` passed 1/1:
  the WarehouseOnly receipt hides location selection; a Locations warehouse
  exposes its receiving bin; an untracked product does not request lot/serial
  identity. `records a one-line receipt and a multi-line receipt with
  lost-response replay recovery` passed 1/1 and persisted separate operational
  and posting dates. It verifies one-line receipt plus two-line exact replay;
  its captured effects did not change on retry. These improve T37/T44 but do
  not prove equivalent committed stock behavior between warehouse modes or the
  complete keyboard/focus UX oracle.
- Export routes are registered for balances, movement history, lot/serial
  traceability, valuation and posted count variance. Branch-scope API tests
  passed for in-scope balance/history/trace exports and denied out-of-scope
  warehouse exports, valuation export without cost access, and count variance
  export without approval access. The count test rejected export before
  posting (`inventory.count_not_posted`), then exported the posted -1-unit
  variance after authorized posting. Fresh `BranchActorReadsOnlyWarehouseScopedInventoryAndVisibleWarehouseList`
  passed 1/1 on `inv-export-pages-20261213`: it posted 30 small receipt lines,
  exported history using 25-row server pages, and independently asserted all
  30 persisted document identities across the two streamed pages. A 30-row
  CSV serializer test also passed; no total export cap was introduced. This
  adds evidence to T25/T26/IN31/IN32 but leaves the broader UI/detail/export
  audit matrix and query-plan acceptance open.
- Final focused IntegrationTests Release build and InventoryTests Release
  build passed with 0 warnings/errors. Integration acceptance passed across
  two clean disposable runs: first run 4/5 (the count-export assertion expected
  `-1`, while correct CSV emitted `-1.000000`); after correcting the
  representation-sensitive assertion, that exact PostgreSQL/API test passed
  1/1. Across these runs the unique focused API cases passed 5/5. Inventory
  closure unit tests passed 6/6 after replacing an unnecessary 10,001-row
  serializer fixture with 30 rows. Frontend typecheck passed. Real-stack
  Playwright passed 2/2 on one seeded disposable runtime. Screenshots
  `16-receipt-one-line-confirmed-ar.png`,
  `17-receipt-multi-line-replayed-ar.png`, and
  `18-issue-multi-line-confirmed-ar.png` were inspected from
  `artifacts/test-results/inv-closure-fast-retry-20261213/screenshots/`.
- Failed first-run test evidence is retained as a diagnostic and is not counted
  as a product defect; the final exact test passed after correcting only the
  expected decimal text format. The broad Groups A–G remain unfinished; this
  update does not promote partial rows by implication. Current disposition is
  **69 PASS / 41 PARTIAL** of 110 engineering rows; IN29 remains a separate
  non-blocking governed deferral, capacity certification is deferred, IN35 is
  human operational acceptance, and overall status remains `NOT_COMPLETE`.

## Remaining 44-row execution update — 2026-12-13

The acceptance run began at `4ae3acd3fce96a90e47d2b5ae7f19fc88b388d10`,
equal to `origin/dev`. The 66 previously accepted rows and their original
evidence remain unchanged. INV-08 and T43 are closed within their stated
oracles; 42 other rows remain PARTIAL with specific gaps in their rows.

- Group E / INV-08: PASS bounded. `TransferKeepsCatalogConversionSnapshotAfterLaterCatalogChange`
  passed 1/1 on disposable runtime `inventory-transfer-conversion-20261213`
  after 339 ordered migration scripts / 29 manifests and Development Seed.
  The persisted transfer retained entered quantity 1, factor 12 and base
  quantity 12 after Catalog changed the effective factor to 24; receipt into
  the destination remained 12 base units. TRX:
  `backend/Tests/Modules/Inventory/TestResults/inventory-transfer-conversion-20261213.trx`.
- Group B / INV-18: factor-12 POS assertion passed, but INV-18 remains PARTIAL
  because unknown historical-origin classification is still unverified.
  `PosCartAndInventoryIssuePreserveFactorTwelveConversion`
  and `T27PartialSalesFulfillmentAndReturnPreserveStockAndRemainingOrder`
  passed 2/2 on `inventory-uom-owner-final-20261213`, after the same 339
  scripts / 29 manifests and Development Seed. The POS acceptance independently
  verifies 1 BOX at factor 12 reserves 12 base units, posts one 12-unit issue,
  and a physical return persists one 12-unit Return movement against the
  original sale-line source; normal Sales partial fulfillment/return remains
  passing. TRX:
  `backend/Tests/Integration/TestResults/inventory-44-uom-owner-final-20261213.trx`.
- Defect corrected: POS had reserved the entered quantity rather than
  `CatalogQuantityConversion.BaseQuantity` and supplied a fixed conversion
  snapshot of 1 to Inventory. POS now reserves base quantity and passes the
  resolved factor snapshot; Inventory recomputes and validates that factor at
  the movement's operational date. Other Sales consumers may omit an expected
  factor and Inventory still records its authoritative conversion snapshot.
- Verification after the final code/test change: IntegrationTests Release
  build and InventoryTests Release build passed with 0 warnings/errors;
  the fresh combined PostgreSQL test run passed 2/2. No UI, migration, public
  HTTP contract, seed, Sales/Collections financial oracle or accepted evidence
  was changed. Earlier failed runs are superseded diagnostics: the first
  exposed the POS conversion defect; a later test query incorrectly used the
  sale-line ID where the owner contract stores the return on its original
  sale-line source reference. The final assertion follows that contract.
- Groups A and F have no newly closed rows in this update. Group C now
  has added adjustment replay/queue API evidence below, but the row remains
  partial pending its remaining UX/revocation conditions.
  Group D gained the scoped read/cost denial evidence above but remains open.
  For group B, reservation cancellation/source purpose and the Purchasing
  promised-date assertion remain open. IN29, capacity deferral and human IN35
  remain separately governed.
- Additional Group D evidence: `BranchActorReadsOnlyWarehouseScopedInventoryAndVisibleWarehouseList`
  passed 1/1 on disposable `inventory-auth-read-matrix-20261213` (339 ordered
  scripts / 29 manifests + Development Seed; TRX
  `backend/Tests/Integration/TestResults/inventory-44-auth-read-matrix-20261213.trx`).
  A branch-scoped actor could read balances, summary, history and visible
  warehouses within scope; history and balances for an out-of-scope warehouse,
  valuation for that product, and balances queried under another legal entity
  were denied. This narrows INV-14/T25/T26/IN32 gaps; it does not cover export
  routes or all resource detail/replay combinations.
- Group C adjustment acceptance: inspection found that replaying an existing
  adjustment idempotency key previously returned a newly generated ID and did
  not compare business payloads. `CreateAdjustmentRequestAsync` now returns the
  persisted request on exact replay and raises `inventory.idempotency_conflict`
  for a changed payload. Expanded `AdjustmentApprovalAndOperationalCutoffDoNotMutateStockBeforePosting`
  passed 1/1 on disposable `inventory-adjustment-replay-final-20261213` after
  339 ordered scripts / 29 manifests + Development Seed (TRX run
  `aabbc9ab-1539-4b66-9539-a656ea2ba16d`). It asserts queue state through
  PendingApproval → Approved → Posted, cutoff denial without stock/financial
  effects, one movement on posting, and exact post replay without extra
  operation/movement/outbox effects. Tested source blobs:
  `InventoryRepository.cs` `a496871562954709e296e200838c35debaf9540e` and
  `InventoryPostgresIntegrationTests.cs`
  `2f7ee991936ba50177deb2b31834bdc666b2f312`. Adjustment UI refresh/revocation
  remains unverified, so INV-05/IN17 are not promoted from this backend proof.
- Group G/T48 concurrent read/write acceptance passed 1/1 in the same fresh
  disposable runtime as the adjustment replay retest: `inventory-final-g-concurrency-20261213`
  (TRX run `322b2ff5-0151-4c03-948f-ccfcd94bfe02`, 339 scripts/29 manifests +
  Development Seed). Six stock issues ran concurrently with twelve balance,
  summary and history readers; each reader observed a bounded persisted
  quantity, final quantity was independently 14 from 20 less six issues, and
  repeated balance-page/history reads added no operation, movement or outbox
  effects. The test source blob is `2f7ee991936ba50177deb2b31834bdc666b2f312`.
  This covers Inventory issue/read concurrency only; POS/receipt contention and
  latency/lock measurements remain open.
- Group H/T43 bounded close: affected POS factor-12 + T27 consumers passed
  2/2; ArchitectureTests passed 23/23 (TRX run
  `8cbf6cf1-1cff-4c3c-9e14-41189f76b802`); disposable OpenAPI contract passed
  1/1 (run `544e2705-5e85-41d4-9ecb-8bc1cbb9af0e`); and a fresh-tenant API
  test passed 1/1 on `inventory-final-optional-module-20261213` (TRX run
  `2f3b8f4f-de92-49ad-97cd-0f062f9f7514`), asserting `module.disabled` and
  `module.unentitled` mutation denials. This satisfies the supported optional
  module lifecycle/authorization absence oracle.
- Current disposition: 68 PASS (66 preserved rows plus INV-08 and T43),
  42 PARTIAL, with IN29/IN35 and approved capacity deferrals
  tracked separately. Overall status remains `NOT_COMPLETE`.

## Historical consolidated acceptance reconciliation — 2026-12-13 (superseded)

This section supersedes stale `NOT RUN`/`PARTIAL` wording only where the exact
oracle below is satisfied. It does not promote broader capabilities based on
related test counts. Source baseline `c774051b2234ca4f6afdaa205c484c1222f011e3`
matched `origin/dev`; no production source changed during this acceptance.

- One disposable PostgreSQL runtime, `inventory-final-accept-20261213`, applied
  the canonical 339 ordered scripts / 29 manifests and Development Seed. The
  selected Inventory PostgreSQL tests passed **16/16** in
  `backend/Tests/Modules/Inventory/TestResults/inventory-final-acceptance-inventory-20261213.trx`.
  Coverage includes exact receipt/issue/reservation quantities, changed-payload
  conflicts, opening-line recovery, lot and serial lifecycle, frozen factor-12
  UOM, count movement reconciliation/zero variance/line identity/location
  scope/scanner ambiguity, held/damaged availability, quality hold/release,
  adjustment/count approval and cutoff, and legal-entity warehouse modes.
- In that first shared-seed runtime, the four selected authorization tests
  produced **2/4** because two fixtures' expected seeded balance/position was
  no longer present after preceding mutating Inventory tests. This was fixture
  order/state contamination, not evidence of a production authorization
  defect. The exact four authorization cases were then rerun on a fresh
  disposable seed (`inventory-auth-clean-20261213`) and passed **4/4** in
  `backend/Tests/Integration/TestResults/inventory-final-acceptance-authorization-clean-20261213.trx`.
  The focused clean rerun included source/destination transfer authorization
  and revocation, branch read scope, receipt cost permission/redaction, and
  count-post permission revalidation. No test code or production behavior was
  changed.
- Both project Release builds passed before runtime: InventoryTests and
  IntegrationTests, zero warnings/errors. The current acceptance did not rerun
  D13/D14, T27/T29/T30/T31/T34, Ledger rollback/RLS, broker recovery, Sales or
  Collections, or the 12/12 interaction matrix; their previous evidence and
  exact run/source identities remain authoritative for their recorded scope.
- Bounded status corrections: INV-08's factor-12 receipt/issue/return case,
  T03's changed-payload batch conflicts, T21's approval/policy/cutoff/post race,
  IN06 projection reconstruction, IN07 frozen Catalog UOM factor, IN10 transfer
  custody, IN14 serial lifecycle, IN15 hold/damaged availability, and IN16
  count snapshot/reconciliation are no longer described as untested. Their
  row dispositions below state whether the exact bounded requirement is now
  PASS or a distinct broader gap remains.
- Two transfer/count authorization tests failed only in the mixed mutated-seed
  run and passed in the clean-seed 4/4 retest. The failed TRX is retained as
  superseded diagnostic evidence and is not counted as a passing result.
- Million-scale and extended capacity certification remain explicitly
  Product Owner-deferred. IN29 remains a non-blocking governed deferral; IN35
  remains separate human operational acceptance. Overall engineering status
  remains `NOT_COMPLETE`.

## Historical bounded owner-integration closure — 2026-12-13 (superseded)

This section is the latest source-bound evidence and supersedes conflicting
older dispositions below. Overall Inventory engineering remains
`NOT_COMPLETE`; IN35 is human operational acceptance, not engineering proof.

- The accepted baseline for this continuation is `4e408d24645bb21dba81b5c72b3cee29c3ea6fa3`, equal to `origin/dev` before changes. Before runtime startup, all 112 individual ledger rows were reconciled against accumulated evidence; duplicate T45/T46 gaps were removed without blanket promotions. The current focused correction campaign used disposable runtime `inventory-close-final2-20261213`, applied 339 ordered scripts from 29 manifests plus Development Seed, and ran only T31 plus Ledger atomicity/security after one independent fixture-expectation correction. IntegrationTests and LedgerTests Release builds passed with zero warnings/errors.
- Independent PostgreSQL owner acceptance passed sequentially: POS
  lot/serial-return lineage **1/1**;
  `T27PartialSalesFulfillmentAndReturnPreserveStockAndRemainingOrder` **1/1**;
  `T29SupplierCreditReturnPostsExactFinancialCorrectionOnce` **1/1**;
  T30 Manufacturing issue/valued-return/output financial lineage **1/1**;
  QA12/QA14 supplier-return restriction and failed-disposition cases **2/2**;
  `RealServiceOutcomesReconcileAcrossOwnedModules` **1/1**. The final Service
  fixture uses available stock in its actual default location and passed with
  the required runtime connection. These focused results do not constitute
  every owner-module or source-lineage scenario.
- Exact integration result files are
  `inventory-final-rem-posreturns-20261213.trx`,
  `inventory-final-rem-t27-20261213.trx`,
  `inventory-final-rem-t29-20261213.trx`,
  `inventory-final-rem-t30-return-20261213.trx`,
  `inventory-final-rem-qa12-20261213.trx`,
  `inventory-final-rem-qa14-20261213.trx`, and
  `inventory-final-rem-service-20261213.trx`, under
  `backend/Tests/Integration/TestResults/`.
- A preceding T30 return-fixture attempt
  (`inventory-final-rem-t30-return-fixed-20261213.trx`) failed because its
  hardcoded 2.5 EGP expected value ignored the weighted unit cost across the
  two persisted Inventory issue operations (actual 2.604167 EGP). The oracle
  was corrected to calculate the expected value independently from those
  persisted issue valuations and quantities; the later
  `inventory-final-rem-t30-return-20261213.trx` passed 1/1. The failed attempt
  is retained as superseded evidence, not counted as a product pass.
- T27's independent fixture now proves partial Sales fulfillment and a
  physical return with persisted stock/order outcomes. This is bounded PASS
  evidence for that oracle; credit-only return behavior remains covered only
  where separately recorded and must not be inferred from the physical return.
- T29 `T29 supplier return credit reconciles PO receipt, correction and Ledger once` passed **1/1** on `inventory-close-t29-20261213` (`inventory-close-t29-20261213.trx`). One PO is received in two separately identified commands, invoiced, commercially credited once, and its second tracked receipt lot is quality-held then physically returned by an approved Quality disposition. Independent assertions verify PO/stock quantities, negative movement, owner lineage, no second credit, replay identity and balanced exact-value Ledger entries. Physical return and commercial credit remain distinct effects.
- T30 now returns unused issued Manufacturing material using cost derived from
  persisted Inventory issue valuation facts (including currency consistency),
  rather than an unvalued receipt. Its fresh PostgreSQL assertions verify the
  returned value, quantity and source, non-empty journal facts/entries, account
  roles and amounts, WIP allocation, output valuation and Inventory control
  reconciliation. Manufacturing-return receipts credit COGS to reverse the
  corresponding issue expense. This is bounded evidence; broader owner/currency
  and reversal cases remain in the individual rows.
- Service's real PostgreSQL oracle passed **1/1** on `inventory-close-final2-20261213` (`inventory-close-t31-service-final-retry-20261213.trx`). It asserts Catalog UOM identity, frozen conversion, entered/base quantity, Service source/order lineage, exact valued issue and return cost/currency, issue replay with one persisted operation/valuation, and persisted return lineage. The independent T30 Manufacturing fixture proves material issue/return/output valuation and no duplicate allocation/completion. These separate owner workflows collectively meet T31; the specification does not require an artificial cross-owner transaction.
- The Inventory valuation UI now distinguishes loading, unavailable, error,
  matched and actual discrepancy states. Missing data displays no financial
  difference. Focused real-stack Playwright passed **1/1** in the same campaign;
  frontend typecheck passed, frontend architecture/fixture/localization gates
  passed, and Inventory frontend slice tests passed **13/13**. Browser case:
  `valuation reconciliation shows unavailable, loading, error, matched and
  actual difference states` in `frontend/tests/e2e/inventory-real-stack.spec.ts`.
- Disposable acceptance runner reported completion and cleaned its owned
  container and bind directory. No shared development database, credentials,
  RLS or volumes were changed.
- T34 passed **1/1** on `inventory-close-t29-20261213` (`inventory-close-t34-20261213.trx`): EA and KG quantities/values remain distinct; an unsupported foreign-currency receipt is rejected before persistence and leaves stock/value unchanged. Existing T07 evidence covers unknown/non-valuated stock; no cross-unit or cross-currency total is inferred.
- Ledger atomicity and security passed **11/11** on `inventory-close-final2-20261213` (`backend/Tests/Modules/Ledger/TestResults/inventory-close-ledger-rollback-rls-final-20261213.trx`), including injected rollback of facts, journal header/lines, audit/outbox and source state, forced RLS/no-bypass, and cross-tenant/entity isolation. Existing broker redelivery, projection rebuild, opening retry and transfer recovery remain at their exact earlier run identities. Historical-cost restatement is not supported or required by the frozen policy; applicable recalculation is projection reconstruction from immutable movement history and approved D14 current-state correction.
- IN33 remains partial for distinct non-capacity workload requirements; million-scale and extended capacity certification are approved deferrals, not passes. IN34 remains partial only for distinct recovery subscenarios not satisfied by the cited projection, broker, opening, transfer, current-value-correction and Ledger rollback evidence. Other open mandatory ledger rows remain individually tracked. IN35 is separate human operational approval.

The complete accumulated queue and prior evidence snapshots follow. Older
sections are historical at their stated run identities and do not override
this current disposition.

## Current final-closure evidence — 2026-12-13

The broad engineering closure remains `NOT_COMPLETE`; this block supersedes
stale runtime/build statements below where they conflict. The prior bounded UI
interaction matrix remains **12/12 PASS** at its recorded run identities.

- This delivery started from `ecc9e86fc7300fcbcffc8f5eabba44f3d38b4938`,
  verified equal to `origin/dev`. The focused D13/D14 real-browser evidence
  below is the latest current evidence; the older rows remain valid only at
  their recorded run identities.
- Fresh local real-stack Playwright campaign
  `inventory-d13-d14-ui-final-20261213` passed **2/2** after one disposable
  PostgreSQL initialization (339 ordered scripts / 29 manifests + Development
  Seed), with API, Worker, Vite and one browser worker. D13 created an output
  allocation policy in Manufacturing costing; a separate authorized actor
  approved it, and persisted state showed one policy line and different
  creator/approver identities. D14 created a +1.25 EGP correction after an
  independently verified 2 × 10 EGP receipt; a separate actor approved and
  posted it. Independent SQL/API assertions found 21.25 EGP carrying value,
  unchanged physical quantity, one posted correction fact, one journal, two
  journal lines, and exact 1.25 EGP debit and credit totals. Product name/SKU
  were resolved through the Catalog contract and shown in the UI. Inspected
  screenshots: `artifacts/test-results/inventory-d13-d14-ui-final-20261213/screenshots/`.
- The affected Playwright cases passed **2/2**; `pnpm run typecheck` passed;
  API and DbMigrator Debug builds each passed with 0 warnings/errors. Earlier
  frontend 327/327, API contracts, and broad release-gate results remain
  historical exact-scope evidence and were not rerun in this focused batch.
- Corrected causes: Manufacturing costing UI looked for permissions on an
  unsupported session-context shape; Development administrator seed omitted
  D14 create/approve permissions; Inventory valuation history lacked
  Catalog-resolved product labels. All three are covered by the fresh browser
  campaign. Broad engineering status remains `NOT_COMPLETE`.
- Final focused D14 T30 passed **1/1** on fresh disposable PostgreSQL TestId
  `inventory-d14-t30-final2-20261213`, after 339 scripts / 29 manifests and
  Development Seed. TRX:
  `backend/Tests/Integration/TestResults/inventory-d14-t30-final2.trx`.
  It proves independent 25 EGP output allocation for each of two production
  orders under one approved policy; a later policy version does not reset the
  order's allocation; backdated current-state correction is rejected after a
  future-dated correction posts; stale/pending source correction does not block
  reversal; and a posted source correction must be independently compensated
  before reversal. Expected values and movement immutability are checked from
  persisted PostgreSQL state. The test-owned container and temporary directory
  were absent after completion.
- T33 and the D13 PostgreSQL policy oracle passed **2/2** on
  `inventory-d13-d14-final3-20261213`; their source paths were unchanged by the
  final T30 fixture assertion correction. Earlier failed T30 attempts in that
  campaign were fixture assertion issues, superseded by the final T30 PASS;
  they are not presented as product failures or accepted evidence.
- Disposable PostgreSQL runtime `inventory-final-closure-20261213d` applied
  **339 ordered scripts from 29 manifests** and the canonical Development Seed
  with separate admin/runtime roles. Selected real PostgreSQL tests passed:
  Integration **4/4** (T30, T33, T46 and D13 policy), Inventory **39/39**,
  Manufacturing **25/25**, and Ledger D14 **4/4**. The runner reported
  acceptance completion and removed its owned container and bind directory;
  no matching acceptance container or volume remained. The outer PowerShell
  wrapper returned exit 1 after those green test summaries, so this is recorded
  as a wrapper-status anomaly rather than a failed test result.
- T30 exercises current D13/D14 behavior: fixed, percentage and residual
  output allocation; Loss retained in WIP; partial/subsequent output and
  additional cost; actual Inventory value and nonempty Ledger journal facts;
  source correction and current-stock value correction; and forward migration
  upgrade simulation with exact layer/valuation reconciliation. T33 covers
  closed-period rejection and permitted next-period reversal. Ledger D14 tests
  verify append-only current-stock correction effects. These are bounded
  synthetic owner fixtures; no company-specific accounting policy is approved
  by this evidence.
- Release builds passed with **0 warnings / 0 errors** for Inventory,
  Manufacturing, Ledger, DbMigrator, IntegrationTests and the three affected
  test projects. Architecture tests passed **23/23**. Repository gates passed:
  31 module manifests, 8 database-policy bootstrap scripts, 342 SQL migration
  policy files, OpenAPI 3.1 contracts including Inventory **65 paths**, API
  drift, breaking-contract checks, frontend boundaries/fixtures/localization,
  and 73 release controls. pnpm reports a non-failing Node engine warning:
  project requires 24.13.0, local runtime is 24.15.0.
- Additional final-candidate regression: Ledger full suite passed **60/60** on
  a fresh seeded disposable database (`inventory-final-ledger-rabbit-20261213`,
  339 ordered scripts/29 manifests), TRX
  `backend/Tests/Modules/Ledger/TestResults/inventory-final-ledger-full-verified.trx`.
  The real Worker broker-recovery scenario passed in that suite; the RabbitMQ
  test broker used ephemeral `tmpfs`, authenticated credentials and was removed
  after the run. A prior 59/60 attempt was due to the harness's wrong RabbitMQ
  password environment key and is superseded by this 60/60 result.
- Analysis suite passed **46/46**, including its PostgreSQL integration cases
  and exact Sales analyzer assertion **2,200 EGP**, on
  `inventory-final-analysis-20261213`; TRX
  `backend/Tests/Modules/Analysis/TestResults/inventory-final-analysis-20261213.trx`.
  Collections real-stack browser run passed **1/1** on
  `inventory-final-collections-e2e-20261213` with API, AnalysisWorker, Vite,
  PostgreSQL and Development Seed. It asserted the six financial metrics:
  gross open/due/overdue debit **622,815 EGP**, open credit **30,550 EGP**,
  and signed net open/due **592,265 EGP**. The populated result visibly showed
  **35 recommendations** and **39 evidence items**. Fresh Arabic, English and
  390px Arabic screenshots were inspected; Arabic customer names are business
  data retained in English locale. Playwright output is in
  `frontend/test-results/analysis-real-stack-Collec-8c48e--handles-409-English-Mobile-chromium/`.
- T42 is now **PASS** for its bounded regression oracle. Human acceptance and
  other unresolved rows remain separate; this does not close the Inventory
  mission.
- IN34 projection-mismatch drill passed **1/1** on fresh migrated/seeded
  PostgreSQL `inventory-final-in34-projection-20261213` (339 scripts / 29
  manifests), command:
  `dotnet test backend/Tests/Integration/IntegrationTests.csproj -c Release --filter 'FullyQualifiedName~InventoryBalanceRebuilderAcceptanceTests'`.
  TRX: `backend/Tests/Integration/TestResults/inventory-in34-projection-20261213.trx`.
  `RebuildRepairsProjectionAndIsIdempotent` rejects an unsafe run, repairs
  deliberately stale and missing balance projections, preserves reservation
  quantities, and verifies a second rebuild makes no changes. This closes
  only the projection mismatch drill; valuation, stuck-transfer, opening,
  RLS-incident, and broker/Ledger recovery drills remain open.
- Current-source Inventory Worker recovery drill passed **1/1** on disposable
  `inventory-final-in34-worker-20261213` (339 scripts/29 manifests + Development
  Seed) with an isolated ephemeral RabbitMQ broker. The real Worker processed
  the requeued/redelivered StockIssued event once; Inbox and Projects source fact
  were singular, with Inventory movement, valuation and Ledger fact/journal
  totals unchanged. TRX `backend/Tests/Integration/TestResults/inventory-final-in34-worker-recovery-20261213.trx`.
  Container and bind-storage cleanup passed; volume count remained 71. This is
  a bounded Worker recovery drill, not completion of the IN34 incident matrix.
- T29's integrated supplier-return financial oracle passed **1/1** on fresh
  migrated/seeded PostgreSQL `inventory-final-t29-return-20261213` (339 scripts
  / 29 manifests), command filter
  `FullyQualifiedName~T29SupplierCreditReturnPostsExactFinancialCorrectionOnce`.
  TRX: `backend/Tests/Integration/TestResults/inventory-final-t29-return-20261213.trx`.
  The test verified two separately keyed partial receipts (received quantity
  1→2), supplier invoice correction, one-unit SupplierCredit credit note,
  exact line net/tax/gross correction, nonempty balanced VendorCreditNote
  journal, credit-only return lineage and replay without duplicate effects.
  T29 remains PARTIAL: combined multi-line physical return, SupplierCredit and
  Quality disposition reconciliation is not established by this fixture.
- D14's real API authorization/publication oracle passed **1/1** on fresh
  migrated/seeded PostgreSQL `inventory-final-d14-api-20261213` (339 scripts /
  29 manifests), command filter
  `FullyQualifiedName~ValueCorrectionApiRequiresScopedCreateAndIndependentApprovalWithoutChangingQuantity`.
  TRX: `backend/Tests/Integration/TestResults/inventory-final-d14-api-20261213.trx`.
  An unprivileged actor was denied without creating a correction; scoped creator
  created it; creator self-approval was denied; a separately authorized actor
  posted one Ledger fact; exact replay returned the same correction and a
  changed payload conflicted. Stock receipt remained one movement totaling +2,
  with one Posted correction event and one InventoryCostAdjustment fact. The
  first test attempt had an incorrect test expectation of two movement rows;
  corrected to the actual single movement with quantity +2 and the focused
  rerun passed. No production code change was needed for that assertion.
- Current Inventory authorization regression passed **5/5** on the same fresh
  migrated/seeded runtime `inventory-final-auth-class-20261213` (339 scripts /
  29 manifests), TRX
  `backend/Tests/Integration/TestResults/inventory-final-auth-class-20261213.trx`.
  The class covered branch-scoped reads and visible warehouse lists, valued
  receipt permission/redaction, D14 value-correction permissions and
  independent approval, source/destination transfer authorization and
  revocation recovery, and physical-count posting permission revalidation.
  This is API integration evidence; it does not replace the separate browser
  revocation run or remaining history/export and multi-entity matrices.
- D13 is implemented under versioned configurable legal-entity/plant policy;
  real-company configuration is not claimed. D14 supports append-only current
  stock FIFO/Moving Average corrections; historical movement/journal rewrites
  are not supported, and consumed source-specific value remains explicitly
  unapplied. IN29 stays a nonblocking governed deferral; IN35 remains human
  operational acceptance.
- Remaining mandatory closure work is still present in the row ledger,
  particularly broader owner/authorization/recovery fixtures, the full IN33
  population/concurrency/latency envelope, remaining IN34 incident drills,
  Sales/Collections final-baseline rerun where affected, and final individual
  row/source-SHA reconciliation. Do not promote the module or claim release
  readiness from this campaign alone.

## Bounded delivery and interaction matrix — current, 2026-12-12

The scoped receipt/issue/traceability and transfer-revocation runtime remains **PASS 3/3** on `inventory-final-runtime-cc6804` (337 ordered migrations + Development Seed). It was retained without rerun.

The previously confirmed multi-line transfer UI gap is corrected: dynamic stable-identity lines support the existing minimum of two through the existing 100-line backend cap, with shared document fields and the existing contract. The real browser create/ship/partial-receipt regression passed **1/1** on the continuation runtime.

The automated 1/20/100 matrix has **12/12 measured PASS rows**. Receipt-1/20 remain from `inventory-measurement-final-20261212`; the other nine prior cases and the multi-line transfer regression remain from `inventory-measurement-continuation-20261212`. The missing Transfer-1 case alone ran in focused disposable runtime `inventory-transfer-one-20261212` after applying 337 ordered migrations and Development Seed. The three-run evidence set spans three disposable initializations. The first receipt-100 attempt coincided with Vite exit `-1073740791`; the owned Vite process alone was restarted and receipt-100 passed. The former Transfer-1 interruption is retained as historical evidence and superseded by the following focused PASS: the test used accessible-name locators, explicit timeouts and Playwright tracing. It measured 1 line, 8 interactions, 0 repeated shared fields, 1 instant confirmation, 4,629 ms browser elapsed, create response 361 ms and shipment response 263 ms. The committed transfer is `Received`, requested/shipped/received 1/1/1, with independently read source stock 10→9 and destination stock 0→1. Exact JSON, logs and trace are under `artifacts/test-results/inventory-transfer-one-20261212/` and `frontend/test-results/`.

| UI case | Disposition | Exact measured outcome |
|---|---|---|
| Receipt 1 | PASS | 1 line; 6 interactions; 0 repeated shared fields; 1 confirmation; browser 3,778 ms; API 482 ms; 1 movement; quantity +1. |
| Receipt 20 | PASS | 20 lines; 82 interactions; 0 repeated shared fields; 1 confirmation; browser 24,152 ms; API 1,139 ms; 20 movements; quantity +20. |
| Receipt 100 | PASS after Vite recovery | 100 lines; 402 interactions; 0 repeated shared fields; 1 confirmation; browser 275,315 ms; API 3,823 ms; 100 movements; quantity +100. |
| Issue 1 | PASS | 1 line; 6 interactions; 0 repeated shared fields; 1 confirmation; browser 3,685 ms; API 463 ms; 1 movement; quantity −1. |
| Issue 20 | PASS | 20 lines; 82 interactions; 0 repeated shared fields; 1 confirmation; browser 24,690 ms; API 975 ms; 20 movements; quantity −20. |
| Issue 100 | PASS | 100 lines; 402 interactions; 0 repeated shared fields; 1 confirmation; browser 290,920 ms; API 3,902 ms; 100 movements; quantity −100. |
| Transfer 1 | PASS | 1 line; 8 interactions; 0 repeated shared fields; 1 instant confirmation; browser 4,629 ms; create 361 ms, shipment 263 ms; persisted `Received`, requested/shipped/received 1/1/1; source 10→9 and destination 0→1. The earlier interruption is historical and superseded. |
| Transfer 20 | PASS | 20 lines; 102 interactions; 0 repeated shared fields; 1 shipment confirmation; browser 23,193 ms; create 674 ms, ship 1,866 ms; 20 shipped, 0 received, status Shipped. |
| Transfer 100 | PASS | 100 lines; 502 interactions; 0 repeated shared fields; 1 shipment confirmation; browser 272,082 ms; create 2,195 ms, ship 8,395 ms; 100 shipped, 0 received, status Shipped. |
| Count 1 | PASS — durable entries | 1 position; 6 interactions; 1 session creation; 1 intermediate save; 0 final postings; browser 2,084 ms; API 266 ms; counted 1/1, total 1. |
| Count 20 | PASS — durable entries | 20 positions; 25 interactions; 1 session creation; 1 intermediate save; 0 final postings; browser 3,476 ms; API 305 ms; counted 20/20, total 20. |
| Count 100 | PASS — durable entries | 100 positions; 107 interactions; 1 session creation; 2 intermediate saves; 0 final postings; browser 13,382 ms; API 485/692 ms; counted 100/100, total 100. |

Count cases measure entry and durable saves only; no approval or final posting is claimed. Transfer-20/100 measure shipment and leave stock in transit; destination receipt is separate. Automated duration and click/fill counts are not employee handling-time evidence. Full field-level details, Playwright logs, service stdout/stderr and process exit evidence are in the Current Status section and local `artifacts/test-results/inventory-measurement-*/` outputs.

This bounded UI assignment remains `NOT_COMPLETE` because human handling time is separate. Its automated matrix is complete at 12/12. D13/D14 now have bounded implementation and runtime evidence above; other mandatory ledger rows remain open. IN29 remains governed/deferred, and IN35 remains separate human acceptance.
## Frozen candidate review — 2026-12-12

Production behavior remains unchanged from `f58528fc8527ede79ac23187390c5d8d44c99a93`;
the only source delta is the T39 acceptance test in
`ProjectsCrossModuleAcceptanceTests.cs`. Its first run exposed a test assertion
mixing the event business identity with RabbitMQ's transport `MessageId`. The
corrected assertion verifies transport identity stability across redelivery,
while the Inbox assertion verifies the event identity. Fresh migrated/seeded
PostgreSQL + RabbitMQ passed **1/1**:
`backend/Tests/Integration/TestResults/inventory-t39-broker-requeue-fixed-20261212.trx`.
The broker marked the recovered delivery as redelivered, the real Worker
processed it once, and Project fact/Inbox plus Inventory movement, valuation,
accounting fact and journal totals remained unchanged. The earlier failed TRX
is retained as superseded test history.

The earlier bounded Outbox recovery run passed **1/1** after a two-minute poll
on fresh migrated/seeded PostgreSQL + RabbitMQ:
`backend/Tests/Integration/TestResults/inventory-t39-stock-outbox-20261212b.trx`.
Worker logs show five 100-message batches and a 12-message batch before target
publication. This proves that bounded Outbox recovery scenario only.

Consolidated disposition from the existing ledger (no new acceptance scope):

- **Confirmed production defects:** none were established by the frozen
  candidate review. This does not imply no defects exist in unverified rows.
- **Actual missing mandatory functionality:** this test-only correction did
  not establish a new absent production behavior. Individually recorded
  `PARTIAL`/`NOT RUN` rows remain mandatory where their gap is behavior rather
  than evidence.
- **Missing acceptance evidence:** browser permission revocation/retry journeys, remaining owner
  financial/reversal cases, larger IN33 measurements, remaining IN34 drills,
  migration/runtime-role checks, and final affected release gates remain open
  as itemized below. PJ45 setup is closed only for the paired 2/2 bounded run
  at `backend/Tests/Integration/TestResults/inventory-project-pj45-recheck-20261212c.trx`.
- **Optional, deferred, or human approval:** D13 versioned output allocation
  and D14 current-stock/source-receipt correction workflows are implemented
  and verified only within the bounded evidence above; broader company policy
  configuration and historical recalculation are not claimed. IN29 remains
  deferred and non-blocking; IN35 requires explicit human operational
  acceptance. These are not engineering PASS and are not waived.

Previously successful evidence remains valid only for the exact bounded
oracle and source identity recorded below, including paired T30/PJ45, T32
FixedAssets allocation, real RabbitMQ duplicate StockIssued delivery, and
generic Ledger worker recovery. T46/IN33 was additionally repeated three
times sequentially on one fresh migrated/seeded database: 1/20/100/500-line
medians were 666.6/1,430.9/5,716.4/25,981.9 ms, with 49/676/3,316/16,516
database commands per run and 8/8 hot-product commits. It does not establish
employee interaction effort or production capacity. No other unchanged
behavior was rerun for this review. The temporary RabbitMQ container was
removed and Docker volume count remained 71.

Current shared Development runtime is unavailable: Docker Engine responds,
but no containers exist and `127.0.0.1:15432` refuses TCP; native PostgreSQL
accepts TCP on 5432 but the configured runtime role is rejected with SQLSTATE
28P01. No credentials or data were changed. This checkpoint remains
**unaccepted** and the mission remains incomplete.

This ledger is the execution queue and the authoritative per-requirement
disposition for the current bounded baseline. It replaces grouped summaries;
an adjacent test count never promotes a row to PASS. `PASS (bounded)` means
the exact behavior named in the row has executable evidence, while a broader
requirement still has an explicit gap. `PARTIAL`, `NOT RUN`, and `OWNER
ACCEPTANCE REQUIRED` remain open work. The bounded T39 outage recovery,
duplicate delivery, and broker redelivery assertions now pass; T39 is closed
for this exact bounded oracle. Historical source identities remain attached
to their evidence rows. The initial transport-identity assertion failure is
retained as superseded test history; the corrected result is the current
evidence. The pushed checkpoint identity is reported with delivery.

## Latest bounded runtime stabilization batch — 2026-12-12

After commit `0aebdffc3ad0824d1671c3c753904ee5b069f59b`, one fresh disposable
PostgreSQL batch applied and verified 335 ordered migrations and the canonical
Development Seed. Inventory PostgreSQL passed **19/19** and transfer
authorization passed **3/3**; TRXs are
`backend/Tests/Modules/Inventory/TestResults/inventory-stabilize-postgres-20261212.trx`
and `backend/Tests/Integration/TestResults/inventory-stabilize-auth-20261212.trx`.
The batch exercised opening-batch recovery, session-wide scan and replay,
warehouse picking/putaway policies, count/transfer behavior and scoped transfer
authorization. Manufacturing P0's two cases were **SKIPPED** because the run
did not set `TODIR_MFG_P0_TEST_CONNECTION` or `TODIR_MFG_P0_TENANT_ID`; this is
not PASS evidence. The earlier T30/T33 PostgreSQL results are preserved as
separate bounded evidence. The runner removed its container/storage and the
Docker volume count remained 71.

The missing Manufacturing test settings were then supplied only inside the
next disposable acceptance scope. Manufacturing P0 passed **2/2** and the IN34
projection rebuild drill passed **1/1** after a fresh 335-script migration and
Development Seed; TRXs:
`backend/Tests/Integration/TestResults/inventory-mfg-p0-20261212.trx` and
`backend/Tests/Integration/TestResults/inventory-in34-rebuild-20261212.trx`.
The IN34 oracle repairs stale and missing projections, preserves reservations,
fails closed on an invalid reservation and is idempotent. Both disposable
runs cleaned their containers/storage and created no Docker volumes.

## INV-01–INV-28 findings

| ID | Exact requirement | Implemented behavior / valid evidence | Missing behavior or evidence; executable action | Disposition | Tested source SHA |
|---|---|---|---|---|---|
| INV-01 | Remove runtime fixtures; real scoped lots/serials lists, zero stock before receipt, reload/second-session truth. | Current real-stack browser run `inv-group-a-trace-pages-20261213` passed the tracked lot/serial lifecycle on the fresh seeded tenant. A new serial remained `PendingReceipt` with no warehouse/location before receipt; lot receipt 2 then issue 1 left quantity 1. The second browser session loaded the real lot and serial lists/details after refresh. Lot history pagination loaded all 26 persisted movements across 25 + 1 rows. | None for this bounded list/detail, pre-receipt, reload, second-session, and history oracle. Cross-scope denial remains under INV-14/IN32. | PASS (bounded traceability list/detail and second-session truth) | Playwright 1/1 `inv-group-a-trace-pages-20261213`; 339 ordered scripts/29 manifests + Development Seed; screenshots inspected under `artifacts/test-results/inv-group-a-trace-pages-20261213/screenshots/` |
| INV-02 | Show actual source lineage or an explicit unavailable state; never fabricate trace. | Current traceability detail reads persisted owner history by lot/serial identity and displays signed movements, operational date, translated movement type, source module and a human legacy reference when available. API assertions verify original source-document identities; unavailable legacy references do not become fabricated document links, and UUIDs are not exposed in the UI. | None for the stated truthful lineage/unavailable-state requirement; universal human document numbers are not an accepted prerequisite. | PASS | Playwright 1/1 `inv-group-a-trace-pages-20261213`; screenshots inspected under `artifacts/test-results/inv-group-a-trace-pages-20261213/screenshots/` |
| INV-03 | Real transfer list/detail with pending, shipped, partial and received states across refresh/actors. | Instant and multi-line In-Transit shipment/partial receipt/final custody pass on PostgreSQL and browser 9/9. T45 additionally proves destination permission revocation after shipment, denied receipt with unchanged custody, then authorized recovery. | No remaining gap for the stated lifecycle and revocation oracle; broader read/detail routes remain under INV-14/T24/T26. | PASS (bounded transfer lifecycle and revocation) | Browser `inventory-final-runtime-cc6804` source `faac456f460ddb77cc4f943ecc00d32d1541e9b5`; API `inventory-final-auth-class-20261213` |
| INV-04 | Read real reservation allocation/source and persist release/cancel results. | PostgreSQL reserve/release/cancel and exact availability oracles verify persisted allocation state and no stock movement on release/cancel; catalog-backed replay and consumption tests verify one issue/outbox effect. T30 separately creates and consumes the reservation from the actual Manufacturing order/material requirement IDs. | None for the stated persisted reservation source/lifecycle oracle. A general manual-reservation history screen is not part of this requirement. | PASS (bounded Inventory and Manufacturing reservation lifecycle) | Inventory PostgreSQL suite `inventory-final-acceptance-inventory-20261213.trx`; T30 `inventory-final-rem-t30-return-20261213`; T22 expiry evidence |
| INV-05 | Server-owned adjustment queue with actual approval/posting and refresh/access truth. | PostgreSQL adjustment policy test proves required approval before effects, independent approval, self-approval denial, one concurrent posting, policy-version revalidation, cutoff rejection, and one immutable audit event for request, approval and confirmation. Real browser test `adjustment queue supports independent approval, posting, refresh, and stock reconciliation` submits under `ApprovalRequired`, approves with a distinct actor, posts one operation/movement, reloads, and verifies persisted `Posted` state and +1 available quantity. | No remaining gap for this bounded adjustment lifecycle. Other count and transfer revocation cases remain in their own rows. | PASS (bounded approval, posting, audit and reload) | PostgreSQL `inventory-adjustment-opening-20261214.trx`; Playwright runtime `inventory-adjustment-browser-accepted2-20261214`, fresh screenshots in `frontend/test-results` and report `frontend/playwright-report` |
| INV-06 | Read actual opening operations/evidence; never infer opening from UI state. | Fresh PostgreSQL opening batch recovery proves committed-line recovery, stable identity, tamper/changed-intent rejection, no duplicate stock and posted-line immutability; prior browser evidence proves opening create/retry/post. New independent valued-opening oracle proves 4 units at EGP 7.25 = EGP 29.00, one valuation/fact/journal, exact debit/credit, source-linked movement, valuation delta and zero reconciliation residual. | None for the stated opening-operation/evidence invariant. History pagination remains separately scoped to report/query rows and is not a prerequisite to prove opening evidence. | PASS (bounded quantity recovery and valued opening financial evidence) | `inventory-final-acceptance-inventory-20261213.trx`; `inventory-valued-opening-20261214.trx`; browser opening identity retained |
| INV-07 | No fallback identity; require valid variant/effective unit/conversion; test non-seeded tenant and alternate UOM. | Fresh-tenant API acceptance creates count UOMs and a new Catalog product, configures factor-12 carton conversion, initializes Ledger and Inventory, and persists an actual 3-carton receipt as 36 base units with the exact conversion snapshot. Existing seeded receipt/issue/return UOM oracle remains valid. | None for the documented non-seeded identity/effective-UOM conversion path. | PASS (fresh tenant + factor-12 movement) | Disposable run `inv-uom-final-20261214`; TRX `backend/Tests/Integration/TestResults/fresh-tenant-uom-accepted-final-20261214.trx`; 345 scripts / 31 manifests + Development Seed |
| INV-08 | Use Catalog UOM, entered unit, decimal precision and frozen backend conversion. | `ProductUomFactorTwelveIsFrozenAcrossCartonReceiptIssueAndReturn` plus `TransferKeepsCatalogConversionSnapshotAfterLaterCatalogChange` pass; transfer history retains entered quantity 1, factor 12 and base quantity 12 after Catalog changes to factor 24, and destination receipt preserves 12 base units. | None for the specified frozen transfer conversion invariant; unrelated UOM policy matrices stay in their own rows. | PASS (bounded) | `backend/Tests/Modules/Inventory/TestResults/inventory-transfer-conversion-20261213.trx`; `inventory-final-acceptance-inventory-20261213.trx`; transfer test source from final candidate |
| INV-09 | Manual reservation has real source identity or authorized owner source; never fake lineage. | T30 creates and consumes a reservation using actual Manufacturing production-order/material-requirement identities. Fresh disposable real-stack browser run `inventory-reservation-ui-20261214` then lost the response after the server committed a manual reservation, closed/reloaded the dialog, replayed the exact command, and verified one persisted reservation, unchanged on-hand, one available-quantity reduction, stable source IDs, and the localized `حجز يدوي` source label without UUID leakage. Changed quantity under the same identity returned 409. | None for owner-source linkage and manual reservation identity/history/replay. | PASS | T30 `inventory-final-rem-service-ui-verified-20261213`; Playwright 1/1 `inventory-reservation-ui-20261214` on fresh 341-script/29-manifest Development Seed runtime |
| INV-10 | Resolve valid currency/cost owner; separate cost view/change permission; support non-valuated stock. | T25 real browser acceptance verified restricted receipt UI/response, cost-free balance/history exports and 403 valuation read/export; PostgreSQL D14 authorization denied cost correction without writes, while independent D14 approval/post verified the authorized value-change path. T34 independently accepts EGP valuations and rejects USD before any Inventory effect; T07 confirms non-valuated quantity has no fabricated financial value. | None for the specified ownership, currency fail-closed, cost permission separation and non-valuated behavior. | PASS (bounded) | `inventory-t25-cost-export-20261214`; `inventory-final-d14-read-auth-retry-20261213.trx`; `inventory-adjustment-browser-accepted2-20261214`; T34 `inventory-close-t34-20261213.trx`; T07 `inventory-closure-t39.trx` |
| INV-11 | Stable logical command identity through lost response/retry; changed payload conflicts across cross-module paths. | Real-stack exact replay and changed-payload conflict are established for receipt, issue, transfer receipt/recovery, adjustment request/posting, opening batches, manual reservations, scanner increments, and owner-source workflows; where applicable, persisted stock, valuation, Ledger, and outbox effects remain single-application. The fresh manual reservation run also survived dialog closure and page reload after a committed response was lost. | None for supported command-recovery paths in the current implementation specification. | PASS | T45 `inventory-final-runtime-cc6804`; adjustment/opening PostgreSQL TRXs dated 2026-12-14; browser `inventory-reservation-ui-20261214`; scanner and owner-run identities retained in their rows |
| INV-12 | Reproduce multi-position count-line collision; use unique IDs, rollback and 1,000+ positions. | Unique count-line IDs, rollback and 1,000-position count are proven; posted operation lineage is now persisted and asserted. | No material gap for the implemented count identity path; broader count matrix remains under INV-21/22. | PASS (bounded) | 62f83216be22c4e02bab505c591792923abbad81 |
| INV-13 | Validate distinct warehouses/locations and reject identical resolved position. | Same-warehouse distinct locations pass; identical position rejection is in PostgreSQL 22/22. | None for the stated invariant. | PASS (bounded) | 62f83216be22c4e02bab505c591792923abbad81 |
| INV-14 | Resolve actual source/destination scope and reauthorize every read/write transition. | Fresh post-platform API regression proves branch-scoped balance/summary/history/warehouse/export reads, denies out-of-scope history/trace/count/valuation export and cross-entity balance reads. Transfer API/browser evidence proves source and destination authorization, cross-entity detail denial, revocation between shipment and receipt with custody unchanged, and authorized recovery. | None for supported source/destination read/write and transition authorization. | PASS | `inventory-auth-platform-regression-20261214.trx` 5/5; transfer/browser `inventory-final-runtime-cc6804` 3/3 |
| INV-15 | Separate complete server aggregates from paged details; critical item after first page must not be omitted. | Server aggregate and bounded cursor page are implemented. T23's fresh PostgreSQL 1,000-position fixture pages all ten pages and verifies the target at the end of the population. | Query-plan and larger population performance remain under IN31/IN33; no duplicate >500 completeness gap. | PASS (bounded 1,000-position completeness) | `inventory-closure-t39.trx`; exact historical source recorded in T23 |
| INV-16 | Reads do not mutate/expire reservations; worker expiry is deterministic and exactly once. | T22 fresh PostgreSQL fixture proves read-side no-write and concurrent expiry exactly once with consistent free stock. | Worker process restart/recovery remains under T39/IN34; no duplicate T22 expiry gap. | PASS (bounded read and expiry behavior) | `inventory-closure-t39.trx`; exact historical source recorded in T22 |
| INV-17 | Bounded batched owner read with full aggregate, cursor/coverage and no N+1. | Sales availability resolves Catalog UOMs in one batch, reads grouped Inventory stock per bounded page, and validates explicit variant coverage. The real PostgreSQL 4-variant/2-page oracle passed in final run `inventory-inv17-t48-final-20261214`; requests over 500 variants are chunked internally without a total-request cap. | No remaining gap for the documented bounded batch/read invariant; extended population capacity remains separately governed under IN33. | PASS (bounded batched owner read) | Current tested worktree based on `c2ea0034d71bf9e8995e9de2527d21debd763632`; TRX `backend/Tests/Modules/Inventory/TestResults/inventory-inv17-t48-final-20261214.trx` |
| INV-18 | POS/Sales UOM conversion and source identity are correct; preserve unknown historical origin. | `PosCartAndInventoryIssuePreserveFactorTwelveConversion` verifies one BOX (factor 12) reserved as 12 base units, issue and physical return each persisted as entered 1 / factor 12 / base 12 against the original sale-line source. T27 covers Sales fulfillment/return. The accepted real Sales oracle `01a2407d-eee3-7b97-bd13-af50045bdfd7` independently classifies the historical source-null amount as `UnknownLegacyOrigin` (1,000 EGP), retains it in the 2,200 EGP total, and reports the attribution warning. | None for the specified supported POS conversion/source lineage and preservation of unknown historical origin. | PASS (bounded POS/Sales source lifecycle and legacy classification) | `backend/Tests/Integration/TestResults/inventory-44-uom-owner-final-20261213.trx`; T27 `inventory-final-rem-service-ui-verified-20261213`; Sales real-stack run `01a2407d-eee3-7b97-bd13-af50045bdfd7` |
| INV-19 | Valued receiving/production output uses owner cost/currency and immutable Ledger valuation. | Final T30 passed **1/1** on `inventory-d14-t30-final2-20261213`; independent PostgreSQL assertions cover actual PO receipt, material issue, partial/subsequent outputs, additional material cost, 25 EGP per independent order, fixed/percentage/residual output allocation, nonempty Ledger facts/journals and exact reconciliation. | Broader owner integrations, additional currencies and remaining financial rows remain. | PASS (bounded Purchasing/Manufacturing/Inventory/Ledger fixture) | Worktree from `ed06aded970998cfe065b131177da5d671259222`; final commit recorded at delivery |
| INV-20 | Return movement keeps return purpose/source/cost/original operation and is not credit-only stock. | Sales physical return and supplier credit, Manufacturing return, Service part return, POS physical return, and cross-period Inventory reversal each have persisted source/quantity/cost or journal assertions. Credit-only return remains distinct from a stock return in the Sales/POS owner workflows. | None for supported return and reversal paths covered by the original operational scope. | PASS (bounded owner return and reversal paths) | T27 `inventory-final-rem-service-ui-verified-20261213`; T29 `inventory-close-rem-20261213`; T30/T31/T33/T28 retained owner run records |
| INV-21 | Count approval/cutoff/concurrency rules cannot be bypassed by posting endpoint. | PostgreSQL acceptance proves backend-enforced independent approval, self-approval denial, stale-policy requeue, cutoff rejection without effects, policy-save/post serialization and concurrent post replay with one movement. Routine direct posting remains governed by configured policy; no universal threshold was added. | None for the stated posting-bypass, approval, cutoff and concurrency invariant. | PASS (bounded count posting controls) | `PhysicalCountBatchBlindAndApprovalControlsUseRealPostgres`; `AdjustmentApprovalAndOperationalCutoffDoNotMutateStockBeforePosting`; fresh Inventory suite TRX retained |
| INV-22 | Inline keyboard/scanner count, scoped population, blind mode, progress, batch validation and large counts. | Inline batch entry, scanner replay, scoped/blind counting, session-wide ambiguous identity handling, and 1,000 positions pass. T46's 12/12 automated UI effort matrix is recorded separately. | No remaining gap for these stated flows; human handling-time measurement is separate operational acceptance, not missing engineering evidence. | PASS (bounded implementation and automated journey evidence) | Inventory count 14/14 browser suite and `inventory-measurement-final-20261212`, `inventory-measurement-continuation-20261212`, `inventory-transfer-one-20261212` |
| INV-23 | Authorized expiry/quarantine/disposition path exists while ordinary pick remains blocked. | QA-27 passed 2/2 on `inventory-final-qa27-20261213`: expired-lot ordinary issue is denied, authorized scrap posts once, replay is idempotent, and restriction is released; current stock read/availability tests preserve held/damaged physical quantities. | Broader quarantine/status authorization variants remain outside the exact expiry/scrap oracle. | PASS (bounded expiry guard and authorized scrap disposition) | `inventory-final-qa27-20261213`; current Inventory TRX supplements availability |
| INV-24 | Mixed currencies fail closed or remain grouped; valuation reconciles with aligned date/currency. | T34's independent mixed-unit/currency oracle preserves separate currency groups and exact totals. D14 current-state correction plus the fresh valued-opening fixture independently reconciles EGP 29.00 (4 × EGP 7.25) to one valuation, accounting fact, and balanced journal on the same supported effective date; no historical restatement is inferred. | None for supported mixed-currency grouping and date-aligned valuation/Ledger reconciliation; historical FX/restatement remains deferred by policy. | PASS (supported date/currency oracle) | T34 `inventory-d13-d14-final3-20261213`; valued opening `inventory-valued-opening-20261214.trx`; D14 final acceptance run retained |
| INV-25 | Promised delivery date is owner-sourced; unknown remains unknown. | Approved Purchasing supply fixture verifies unknown promised date stays null, PO and source-line identities remain stable, remaining quantity is exact, and order date is not substituted. | No gap for the specified unknown-date invariant; other supplier promise workflows are not implied. | PASS (unknown promise/source identity) | Disposable `inv-closure-fast-20261213`; `PurchasingSupplyLeavesPromiseUnknownAndPreservesSourceIdentity` 1/1 |
| INV-26 | Resolve trusted workspace/default assignment; ambiguous choices are explicit; no fake source/default quantity/UOM/currency. | All Inventory date defaults use the selected legal entity timezone from session context. Deterministic formatter vectors distinguish Cairo/New York dates for one UTC instant, and the final real-browser receipt verifies operational/posting defaults against the live entity zone. Explicit warehouse choice and conditional location/traceability fields remain verified. | None for the bounded current/default and ambiguity behavior. | PASS (bounded) | `formatting.test.ts` 11/11; `inv-final-five-row-closure-20261214` Playwright receipt case; `receipt location entry follows each warehouse tracking mode` in `inv-closure-fast-retry-20261213` |
| INV-27 | Preserve slice tests and add unmocked real-stack owner-document lifecycle tests. | Accumulated real API/PostgreSQL/browser journeys and independent Sales, POS, Purchasing, Manufacturing, Service, Projects, Quality and Fixed Assets owner fixtures exercise persisted document lifecycle and financial/stock outcomes without mocked financial sources. New final worktree Release builds and the focused PostgreSQL batch/read races passed. | No gap for the specified owner-document lifecycle evidence; broader requirements remain itemized in their own rows. | PASS (bounded cross-owner lifecycle evidence) | Existing exact run identities in rows T27/T29/T30/T31/T33/T34 plus current focused TRXs |
| INV-28 | Unknown authorization fails closed; no cost/source disclosure or stale cross-context cache. | Supported API read/detail/history/export routes are tested for authorized scope and cross-branch/entity denial; cost-restricted exports and value APIs redact/deny costs; source and scanner identity remain tenant/entity-scoped; transfer and count transitions reauthorize after revocation. | None for the supported resource and export surfaces represented by the acceptance suite. | PASS (bounded supported surfaces) | `inventory-auth-platform-regression-20261214` 5/5; `inventory-auth-restart-final-20261214` 2/2; `inventory-t25-cost-export-20261214` Playwright 1/1; `inventory-scan-ambiguity-20261212.trx`; `inv-final-five-row-closure-20261214` browser run |

## T01–T48 acceptance oracles

| ID | Exact oracle | Current evidence | Required executable action / gap | Disposition | Tested source SHA |
|---|---|---|---|---|---|
| T01 | Receipt 100, issue 30, reserve 20 → on-hand 70, reserved 20, free 50; release → free 70. | Current migrated/seeded PostgreSQL run passed `ReceiptIssueReserveAndReleaseMatchExactAvailabilityOracle`: 70/20/50, then 70/0/70; TRX `backend/Tests/Modules/Inventory/TestResults/inventory-module-r11.trx`. | No gap for the stated quantity/reservation oracle; broader owner-source reservation lifecycle remains open. | PASS (bounded) | Dirty candidate based on 763c55dfe0f93feb904765cdb5c231c79eb92045; no tested commit SHA |
| T02 | Carton 12 base units; reserve/issue/return use exactly 12, with frozen factor. | Current migrated/seeded PostgreSQL run passed `ProductUomFactorTwelveIsFrozenAcrossCartonReceiptIssueAndReturn`: factor 12, reservation 12 base units, carton issue/return 12 base units, and all history rows snapshot factor 12; TRX `backend/Tests/Modules/Inventory/TestResults/inventory-module-r11.trx`. | No gap for the stated conversion oracle; broader POS/Sales owner matrix remains open. | PASS (bounded) | Dirty candidate based on 763c55dfe0f93feb904765cdb5c231c79eb92045; no tested commit SHA |
| T03 | Exact lost-response replay is same operation; changed payload conflicts. | T45 real-stack receipt/issue lost-response replay after dialog closure/reload proves same operation and no duplicate financial/stock effects. Current PostgreSQL receipt and issue batch tests each reject changed payload for the same command/document identity. | No gap for the specified replay/conflict oracle; broader resource-specific retries remain under their owner rows. | PASS (bounded receipt/issue replay and changed-payload conflict) | T45 browser run/source retained; current `inventory-final-acceptance-inventory-20261213.trx`, source c774 |
| T04 | Concurrent issues 8 from free 10 permit exactly one completion. | Current migrated/seeded PostgreSQL run passed `ConcurrentIssuesOfEightFromFreeTenCommitExactlyOnce`: one command committed, one rejected, final on-hand/free 2/2; TRX `backend/Tests/Modules/Inventory/TestResults/inventory-module-r11.trx`. | No gap for the stated Inventory issue race; broader cross-owner concurrency remains open. | PASS (bounded) | Dirty candidate based on 763c55dfe0f93feb904765cdb5c231c79eb92045; no tested commit SHA |
| T05 | FIFO 10@5 + 10@7; issue 12 → cost 64, carry 56. | `InventoryCostingTests.FifoAcceptanceVectorUsesApprovedBusinessValues` asserts cost 64, quantity 8, carrying value 56; fresh PostgreSQL FIFO fixture also asserts the corresponding 960 carrying-value result for 100/120 layers. | Ledger fact/control reconciliation remains open. | PASS (bounded) | 62f83216be22c4e02bab505c591792923abbad81 |
| T06 | Moving average 10@5 + 10@7; issue 12 → value 72, carry 48. | `InventoryCostingTests.MovingAverageAcceptanceVectorUsesApprovedBusinessValues` asserts value 72, quantity 8, carrying value 48 and average 6. | Valued owner/Ledger reconciliation remains open. | PASS (bounded) | 62f83216be22c4e02bab505c591792923abbad81 |
| T07 | Non-valuated quantity has no fabricated zero financial value; service is non-stock. | Fresh seeded PostgreSQL Inventory **32/32** ran the non-valuated receipt/issue oracle: valuation, accounting-fact, journal and outbox counts stayed unchanged and valuation read returned null. The canonical Service variant `0017` rejected a stock-tracked profile with `inventory.service_cannot_be_stock_tracked`; effects stayed unchanged. TRX `backend/Tests/Modules/Inventory/TestResults/inventory-closure-t39.trx`. | Broader owner-source purpose and scrap/return matrix remains under T09/T13/T27/T31. | PASS (bounded — non-valuated stock and Service profile) | Dirty candidate based on 763c55dfe0f93feb904765cdb5c231c79eb92045; no tested commit SHA |
| T08 | Instant transfer 10 A→B; entity total unchanged and no consumption/duplicate valuation. | Current migrated/seeded Inventory **32/32** includes `InstantAndInTransitTransfersConserveStockAndAreReplaySafe`; current real browser suite includes a committed instant transfer and verifies persisted balances after refresh. | None for covered transfer path. | PASS (bounded) | Dirty candidate based on 763c55dfe0f93feb904765cdb5c231c79eb92045; no tested commit SHA |
| T09 | Same warehouse, distinct locations allowed; identical resolved position rejected. | Current Inventory **32/32** includes `SameWarehouseDistinctLocationsAreValidTransferPositions`, verifying distinct locations are allowed and identical resolved positions are rejected. | None for stated oracle; broader location access policy remains T24/T26. | PASS (bounded) | Dirty candidate based on 763c55dfe0f93feb904765cdb5c231c79eb92045; no tested commit SHA |
| T10 | Ship 10, receive 6 then 4; transit/destination quantities and replay exact. | Current Inventory **32/32** includes transfer conservation and `MultiLineTransferDocumentHasStableLinesAndRecoverableShipping`; real browser proves multi-line shipment, partial receipt and refresh recovery. | None for the stated custody/replay path; source/destination revocation remains T24/T45. | PASS (bounded) | Dirty candidate based on 763c55dfe0f93feb904765cdb5c231c79eb92045; no tested commit SHA |
| T11 | Destination shortage/damage retains real outstanding custody or approved disposition. | Fresh migrated/seeded PostgreSQL focused transfer oracle passed **1/1** on `inventory-final-t11-damage-20261213`; `InstantAndInTransitTransfersConserveStockAndAreReplaySafe` proves 1 damaged unit enters destination as unavailable `Damaged`, 3 units remain `InTransit`, 3 good units can be received later, total quantity is conserved, over-receipt has no effects, and replay with changed destination status conflicts. TRX `backend/Tests/Modules/Inventory/TestResults/inventory-t11-damage-receipt-20261213.trx`. Real-stack browser multi-line transfer scenario passed **1/1** on final UI copy `inventory-final-t11-browser-copy-20261213`; the Arabic damage checkbox was keyboard operable, request carried `destinationStatus=Damaged`, transfer remained partially received with 1.75 in transit, Available did not increase, and Damaged increased by 0.25. Screenshots `artifacts/inventory-implementation-20261208/screenshots/21-transfer-damaged-receipt-ar.png` and `12-transfer-multi-line-partial-ar.png` were opened and inspected. | Additional Quality disposition lifecycle and broad damaged/shortage owner reconciliation remain outside this exact receipt oracle. | PASS (bounded destination custody/disposition and retry behavior) | Worktree based on `ef98adc5f721edc3c3331dd222c8941bb11f711b`; uncommitted candidate |
| T12 | Quality hold 15/100 then release 5 preserves total and changes free 85→90. | Current fresh PostgreSQL Inventory **32/32** includes `QualityHoldAndReleasePreserveTotalAndAdjustFreeQuantity`: total 100, Available 85→90, QualityHold 15→10. | No gap for the stated status conservation oracle; authorized disposition and owner quality matrices remain open. | PASS (bounded) | Dirty candidate based on 763c55dfe0f93feb904765cdb5c231c79eb92045; no tested commit SHA |
| T13 | Expired lot normal pick denied; authorized scrap changes quantity with evidence. | Fresh T13 expiry/picking proof remains; current disposable PostgreSQL `inventory-final-qa27-20261213` additionally passed QA-27 **2/2**, including authorized Quality scrap of 2 units from an expired lot, normal issue denial (`inventory.lot_unavailable_or_expired`), independent approval, one persisted Inventory operation/movement, idempotent replay, and released Quality restriction. TRX `backend/Tests/Integration/TestResults/inventory-final-qa27-20261213.trx`. | Other lot mutation and traceability cases remain in IN13; T13's stated expired-lot scrap oracle is covered. | PASS (bounded expiry/scrap control) | `inventory-final-qa27-20261213` |
| T14 | Lot/serial without receipt has zero on-hand and truthful identity/dates. | Current fresh PostgreSQL Inventory **32/32** executed T01 lot creation/reload with quantity 0 and dates intact, plus serial creation/reload as `PendingReceipt` with null current warehouse/location. TRX `backend/Tests/Modules/Inventory/TestResults/inventory-closure-t39.trx`. | Broader owner-document identity history remains under T15/T27/T31. | PASS (bounded) | Dirty candidate based on 763c55dfe0f93feb904765cdb5c231c79eb92045; no tested commit SHA |
| T15 | Serial receives/dispatches once; duplicate/over-quantity rejected; history complete. | Current fresh PostgreSQL Inventory **32/32** executed serial receipt, reservation consumption, `Issued` state with cleared location, over-issue denial, and concurrent duplicate-number creation admitting exactly one serial. TRX `backend/Tests/Modules/Inventory/TestResults/inventory-closure-t39.trx`. | Broader owner-document serial lineage matrix remains open. | PASS (bounded) | Dirty candidate based on 763c55dfe0f93feb904765cdb5c231c79eb92045; no tested commit SHA |
| T16 | Two-plus-position count has unique IDs and complete snapshot. | Current fresh PostgreSQL Inventory **32/32** includes unique complete count snapshots, location scope and a 1,000-position test paging all rows in ten bounded pages. TRX `backend/Tests/Modules/Inventory/TestResults/inventory-closure-t39.trx`. | None for the stated identity/snapshot oracle. | PASS (bounded) | Dirty candidate based on 763c55dfe0f93feb904765cdb5c231c79eb92045; no tested commit SHA |
| T17 | Snapshot 20, issue 3 before observation, count 16 → observed expected 17, variance -1; preserve movements committed after observation. | Current fresh seeded PostgreSQL Inventory **32/32** reconfirmed movement-sequence watermarks: after-observation +2 receipt is preserved, variance remains -1 and final on-hand is 18; TRX `backend/Tests/Modules/Inventory/TestResults/inventory-full-20261212.trx`. | Broader lock-wait sampling remains under T40. | PASS (bounded; concurrency accepted separately) | Dirty uncommitted candidate based on 763c55dfe0f93feb904765cdb5c231c79eb92045 |
| T18 | Blind user never receives expected/count/difference, including API/cache. | Current Inventory **32/32** includes the real PostgreSQL blind-count API protection test; current real browser suite verifies a populated blind count omits book quantity and an independent approver posts it. | None for covered blind-read boundary; full cache/intermediary matrix remains outside this bounded proof. | PASS (bounded) | Dirty candidate based on 763c55dfe0f93feb904765cdb5c231c79eb92045; no tested commit SHA |
| T19 | Above-policy count requires independent review; no self-approval or bypass. | Current real browser suite proves the count creator cannot self-approve, a distinct approver approves and posts, and persisted balances reflect the posting. Focused current API authorization integration passed within **5/5**. | Configurable threshold variants and race matrix remain. | PASS (bounded) | Dirty candidate based on 763c55dfe0f93feb904765cdb5c231c79eb92045; no tested commit SHA |
| T20 | Routine authorized zero-variance count posts no adjustment and completes audit. | Current fresh PostgreSQL Inventory **32/32** entered 16 against expected 16, posted variance 0, retained on-hand 16, and left movement count unchanged. TRX `backend/Tests/Modules/Inventory/TestResults/inventory-closure-t39.trx`. | Broader policy-threshold variants remain open under T21. | PASS (bounded) | Dirty candidate based on 763c55dfe0f93feb904765cdb5c231c79eb92045; no tested commit SHA |
| T21 | Approval/posting race revalidates actor/scope/version/policy/period; one posting. | Current PostgreSQL count control oracle proves independent actor approval, self-approval denial, policy-version revalidation, cutoff rejection without effects, concurrent policy-save/post serialization and one posting under duplicate concurrent commands. Clean-seed API retest proves post permission is rechecked after approval. | No remaining gap for the specified approval/post race oracle; distinct broader risk-threshold policy combinations remain with their owning requirements. | PASS (bounded approval, policy, period and concurrency oracle) | `inventory-final-acceptance-inventory-20261213.trx` and `inventory-final-acceptance-authorization-clean-20261213.trx`, source c774 |
| T22 | Reservation read does not write; expiry worker exactly once and free stock is consistent. | Current fresh PostgreSQL Inventory **32/32** proves read-side balance/outbox counts unchanged and concurrently expires a reservation twice with exactly one `Expired` event and consistent free stock. TRX `backend/Tests/Modules/Inventory/TestResults/inventory-closure-t39.trx`. | Worker process restart/broker recovery remains open. | PASS (bounded) | Dirty candidate based on 763c55dfe0f93feb904765cdb5c231c79eb92045; no tested commit SHA |
| T23 | >500 balances aggregate completely; critical item after first page is not omitted. | Current fresh PostgreSQL Inventory **32/32** pages all 1,000 balance positions in ten pages of 100 and asserts the final location. TRX `backend/Tests/Modules/Inventory/TestResults/inventory-closure-t39.trx`. | Query-plan/latency and larger-than-1,000 scale remain open. | PASS (bounded) | Dirty candidate based on 763c55dfe0f93feb904765cdb5c231c79eb92045; no tested commit SHA |
| T24 | Warehouse/branch scope controls reads, ship and receive. | Consolidated disposable real-stack browser run `inventory-final-runtime-cc6804` passed transfer revocation journey on tested source `faac456f460ddb77cc4f943ecc00d32d1541e9b5`: after shipment, destination permission was revoked; browser receipt returned 403; received quantities remained zero and status stayed Shipped; permission regrant allowed partial receipt. Current API authorization class `inventory-final-auth-class-20261213` **5/5** additionally verifies branch-scoped reads/warehouse visibility and source/destination transition authorization/revocation. | Other branch/entity resource read/detail combinations remain outside these exact scenarios. | PASS (bounded API + browser scope/revocation coverage) | Current worktree based on `ef98adc5f721edc3c3331dd222c8941bb11f711b`; historical browser source SHA retained above |
| T25 | Cost-restricted user performs physical task without cost in API/UI/history/export; cost mutation unauthorized. | Existing API test denies value-correction creation and verifies zero correction rows. New real browser test `cost-restricted clerk can complete a receipt without cost fields or valuation disclosure` passed 1/1 on `inventory-t25-cost-export-20261214`: the limited actor posted one receipt (+1 available, exactly one movement), the form and receipt response contained no cost fields, history/balance exports retained source/quantity columns without valuation data, and valuation read/export were 403. Prior authorization evidence covers scoped export and count-variance approval. | None for this T25 cost-disclosure and mutation-authorization oracle. | PASS | `backend/Tests/Integration/TestResults/inventory-final-d14-read-auth-retry-20261213.trx`; Playwright `inventory-t25-cost-export-20261214`; inspected screenshot `artifacts/inventory-implementation-20261208/screenshots/cost-restricted-receipt-no-cost-fields-ar.png` |
| T26 | Cross-tenant/entity IDs and revoked access fail closed with no leakage. | Current 5/5 disposable PostgreSQL/API regression after platform lifecycle changes proves branch-scoped balance/summary/history/export, denied out-of-scope warehouse/history/trace/count/valuation exports, denied cross-entity balance and transfer-detail reads, and cost redaction. A distinct transfer acceptance denies destination receipt after permission revocation without changing InTransit custody and then permits authorized recovery. Forced-RLS/no-bypass and cross-tenant/entity isolation evidence remain valid. | None for the cross-scope denial and revocation oracle. This does not claim production certification. | PASS (bounded supported-resource matrix) | `inventory-auth-platform-regression-20261214.trx` 5/5; transfer revocation `inventory-final-runtime-cc6804`; Ledger isolation `inventory-close-final2-20261213` |
| T27 | Partial sales fulfillment/return changes actual issue/return only; credit-only return no stock. | `T27PartialSalesFulfillmentAndReturnPreserveStockAndRemainingOrder` passed **1/1** on fresh migrated/seeded `inventory-final-rem-service-ui-verified-20261213`; persisted partial fulfillment and physical return quantity/order results were asserted. | Credit-only return must be assessed by its separate oracle; this physical-return case does not establish it. | PASS (physical partial fulfillment/return bounded oracle) | Worktree based on `14261f40968516b829f5f94d2ac11588236c91c3`; final delivery identity recorded after commit |
| T28 | POS cash/card/anonymous/named/offline recovery moves stock once and retains latency gate. | Existing POS checkout, payment, anonymous/named, offline recovery, owner-source and stock-once assertions remain valid at their recorded source. Repeated runtime acceptance passed 1/1 after provisioning a valid signed test entitlement and exercised warmed catalog/report samples, search, cart scans, concurrent terminal reads and the unchanged p95 assertions. | No gap for the bounded supported POS workflows and runtime latency oracle. Local results do not establish production capacity. | PASS (bounded POS workflows and latency gates) | `RepresentativeCatalogAndReportReadsStayBoundedUnderRepeatedRuntimeLoad` 1/1, Release IntegrationTests, disposable PostgreSQL continuation 2026-12-14; existing POS 16/16 and T28 owner/source runs retained |
| T29 | PO partial receipt/return/quality hold; owner remaining qty and financial credit are correct. | `T29 supplier return credit reconciles PO receipt, correction and Ledger once` passed 1/1 on `inventory-close-t29-20261213`; 339 scripts/29 manifests + Development Seed. One PO is partially received twice, invoiced, commercially credited once, and a second tracked lot is quality-held and physically returned via independently approved Quality disposition. Assertions prove PO and stock quantities, negative movement, owner lineage, no duplicate credit, replay, and exact balanced journal values. | No remaining gap for this T29 oracle; other supplier-credit workflows remain under their own rows. | PASS (bounded T29 oracle) | `backend/Tests/Integration/TestResults/inventory-close-t29-20261213.trx`; tested delivery candidate
| T30 | Valued PO receipt and manufacturing output reconcile immutable cost/currency/Ledger. | Final T30 passed **1/1** on `inventory-d14-t30-final2-20261213`; plus the current-source integrated return/output case passed **1/1** on `inventory-final-rem-service-ui-verified-20261213`, with 339 scripts/29 manifests and Development Seed. The latest fixture derives returned material cost/currency from persisted Inventory issue valuation facts and independently asserts return value/quantity/source, nonempty accounting facts/journals, account roles and amounts, WIP/output allocation and Inventory control reconciliation. Existing T30 also covers valued receipt/issue/output, partial/subsequent output, additional cost, frozen allocation policy, two independent orders, date boundary and reversal controls. | Broader currency and owner matrix remain; company-specific policy approval is not claimed. | PASS (bounded owner and correction fixtures) | Worktree based on `14261f40968516b829f5f94d2ac11588236c91c3`; final delivery identity recorded after commit |
| T31 | Production issue/return/output and service parts preserve source/UOM/cost and no duplicate completion. | Independent Manufacturing T30 evidence plus `RealServiceOutcomesReconcileAcrossOwnedModules` passed 1/1 on `inventory-close-final2-20261213`. Service assertions cover source/order lineage, Catalog UOM/frozen factor, entered/base quantity, issue/return cost and currency, and exact issue replay with one operation/valuation; T30 covers valued Manufacturing material/output/return and no duplicate allocation/completion. The specification accepts independent owner workflows. | No remaining gap for T31; broader owner integrations remain in their own rows. | PASS (bounded independent workflows) | Service TRX `backend/Tests/Integration/TestResults/inventory-close-t31-service-final-retry-20261213.trx`; Manufacturing T30 identity recorded above
| T32 | Project consumption/reversal and asset candidate have one actual owner event. | Fresh seeded PostgreSQL paired T30/PJ45 passed **2/2** after extending the workflow through FixedAssets candidate approval and allocation (`backend/Tests/Integration/TestResults/inventory-fixedassets-allocation-t32-20261212.trx`). A real 2-unit/200 EGP Inventory source becomes one Approved candidate; allocation to a same-entity EGP asset increases book original cost by exactly 200 EGP and writes one Acquisition book transaction tied to the source allocation. Project issue/reversal assertions also pass after T30 in the same database. | No gap for the stated bounded owner-event oracle. Wider owner/reversal and Ledger accounting matrix remains under T27/T33/IN19–IN25. | PASS (bounded Inventory→FixedAssets allocation and Projects issue/reversal) | Dirty candidate based on 39c47f77202f8b5c2b7b07815e842e7ba39aee6d |
| T33 | Cross-period reversal retains original and posts signed compensating entries. | Fresh disposable PostgreSQL + Development Seed, TestId `inventory-final-closure-20261213d`: selected Integration test passed within 4/4. Assertions cover signed quantity/value, immutable original movement, nonempty reversal accounting fact/journal, exact amounts, zero scoped reconciliation, closed-period denial, and authorized next-period reversal. | Broader currencies/owner reversal matrix and final-baseline binding remain. | PASS (bounded cross-period Inventory reversal) | Worktree based on `ef98adc5f721edc3c3331dd222c8941bb11f711b`; final commit SHA pending |
| T34 | Mixed units/currencies are not meaninglessly summed; known/unknown stay separate. | Independent PostgreSQL oracle passed 1/1 on `inventory-close-t29-20261213`: EA and KG quantities/values remain separate; unsupported foreign-currency receipt is rejected before any operation/movement/valuation write and stock/value are unchanged. Existing T07 evidence covers unknown/non-valuated stock; no mixed-unit or cross-currency total is inferred. | No remaining gap for the original T34 invariant. | PASS (bounded mixed-unit/currency oracle) | `backend/Tests/Integration/TestResults/inventory-close-t34-20261213.trx`; tested delivery candidate
| T35 | API failure differs from truly empty; retry is available and no demo data appears. | On the real seeded API/PostgreSQL browser stack, a controlled 503 for the balances read showed the localized load-error state, did not render the empty-state message, then a user retry returned HTTP 200 and rendered seeded balance rows. Test: `frontend/tests/e2e/inventory-real-stack.spec.ts` (“shows a recoverable load error instead of an empty stock state”); screenshot pair: `artifacts/test-results/inventory-acceptance-20261212-final/screenshots-recovery-final/14-stock-load-error-ar.png` and `15-stock-load-recovered-ar.png`; Playwright `.last-run.json` reports `passed`, no failed tests. | None for the stated stock-read failure/empty/retry oracle. Other resource-specific error journeys remain under their own rows. | PASS (bounded — stock balance read) | Dirty candidate based on 763c55dfe0f93feb904765cdb5c231c79eb92045; no tested commit SHA |
| T36 | Reload/second user/restart reflects server truth. | API acceptance passed 2/2 on disposable PostgreSQL in `inventory-auth-restart-final-20261214`: the receiving actor was denied after permission revocation, the host was disposed/recreated, a separately authenticated actor still observed `Shipped` with zero received quantity, then destination permission was restored and receive recovery committed exactly once. Earlier real-stack browser evidence separately covers browser reload of transfer/count/scanner state and independent count approval. | None for the tested transfer restart/revocation recovery and existing browser reload behaviors. | PASS (bounded restart and recovery) | `backend/Tests/Integration/TestResults/inventory-final-auth-restart-20261214.trx`; run `inventory-auth-restart-final-20261214`, 2/2 |
| T37 | Simple warehouse and complex location profiles expose only necessary fields with same invariants. | Real browser field comparison proves WarehouseOnly omits location and nontracked trace inputs while Locations exposes a valid receiving bin. PostgreSQL IN03 exercises WarehouseOnly, Locations and HierarchicalLocations with committed receipt balances and exact warehouse-mode invariants. | None for the supported simple/location mode visibility and movement invariants. | PASS (bounded UI + PostgreSQL mode behavior) | Browser `inv-closure-fast-retry-20261213`; `IN03WarehouseModesOperateConcurrentlyWithinOneLegalEntity` in Inventory PostgreSQL suite |
| T38 | 20-line receipt/issue/transfer avoids repeated source data and has stable intent/recovery. | Disposable PostgreSQL acceptance passed 3/3 in `inventory-20-line-replay-final-20261214`: 20-line receipt, issue and transfer retained stable document/line identities across exact replay, rejected changed payloads without duplicate effects, and transfer partial/final line receipts reconciled. The existing UI matrix separately measured repeated entry and interactions at 1/20/100 lines. | None for the specified 20-line stable intent, exact replay, changed-payload rejection and receipt/issue/transfer lifecycle. | PASS (bounded 20-line recovery) | `backend/Tests/Modules/Inventory/TestResults/inventory-final-20-line-replay-20261214.trx`; run `inventory-20-line-replay-final-20261214`, 3/3; existing 12/12 effort matrix |
| T39 | Middle-line batch failure/broker redelivery has correct boundaries and no double stock/Ledger. | Fresh seeded Inventory **32/32** proves invalid middle UOM rolls back all lines/effects and corrected batch commits +9 once; exact replay adds no stock/Ledger effects (`inventory-full-20261212.trx`). Real RabbitMQ Worker duplicate delivery passes **1/1** (`inventory-t39-rabbit-asserted-20261212.trx`): one Project fact/Inbox row and unchanged Inventory/Ledger effects. Generic Ledger real-worker recovery passed **1/1** (`inventory-outbox-recovery-ledger-20261212.trx`). Inventory-source Outbox recovery passes **1/1** after draining 512 seeded backlog events (`inventory-t39-stock-outbox-20261212b.trx`). Broker consumer-channel loss/requeue passes **1/1** on fresh migrated/seeded PostgreSQL + RabbitMQ (`inventory-t39-broker-requeue-fixed-20261212.trx`): broker marks delivery redelivered; Worker processes it once; Project fact/Inbox and Inventory movement/valuation/accounting facts/journals remain unchanged. | No remaining gap for this bounded T39 oracle; larger broker/load scenarios remain within IN33. | PASS (bounded T39 oracle) | Tested source `b290f84bbf3f4f947c1fd1c8b688b5f2de7ce237`; 335 migrations and Development Seed |
| T40 | 1,000+ count with simultaneous movement has complete progress/no lost updates and measured locks. | Current fresh seeded PostgreSQL `InventoryTests` passed **32/32** (`backend/Tests/Modules/Inventory/TestResults/inventory-full-20261212.trx`). Current focused large-count/lock run passed **1/1** (`backend/Tests/Modules/Inventory/TestResults/inventory-t40-locks-final-20261212.trx`): 1,000 counted positions, 8 concurrent same-location receipts, final Posted state, zero variance, target stock 9; 96 `pg_locks` samples observed up to 6 simultaneously blocked locks; overlapping entry/movement took 6,989.5 ms. | Repeated latency distributions and the broader IN33 population envelope remain; no production capacity claim. | PASS (bounded T40 oracle) | Dirty uncommitted candidate based on 763c55dfe0f93feb904765cdb5c231c79eb92045 |
| T41 | Fresh migration and forward upgrade preserve invariants, seed, checksums, RLS and no reset. | Fresh/upgrade migration evidence and checksum gates pass. | Rebind final migration evidence to current SHA. | PASS (bounded) | 62f83216be22c4e02bab505c591792923abbad81 |
| T42 | Sales 2,200 EGP and Collections 622,815/30,550/592,265 EGP remain exact. | Sales analyzer exact-value assertion passed in Analysis **46/46**. Real seeded Collections browser/API run asserted all six exact metrics; populated result showed 35 recommendations and 39 evidence items. Fresh screenshots inspected. | Broader Inventory ledger remains open; T42 only covers the named financial oracle and its displayed counts. | PASS (bounded regression oracle) | `inventory-final-analysis-20261213`; `inventory-final-collections-e2e-20261213` |
| T43 | Downstream contracts pass; disabled optional module has graceful absence and no unauthorized mutation route. | After final POS/Inventory changes, ArchitectureTests passed 23/23, IntegrationTests Release build passed, OpenAPI contract passed 1/1, POS factor-12 + T27 passed 2/2, and a fresh-tenant Quality lifecycle API acceptance passed 1/1 for ReadOnly, Disabled and unentitled mutation denial with the supported error codes. | None for the supported module lifecycle and authorization-absence oracle in this bounded scope. | PASS (bounded) | Architecture TRX `backend/Tests/Architecture/TestResults/inventory-closure-architecture-20261213.trx`, run `8cbf6cf1-1cff-4c3c-9e14-41189f76b802`; OpenAPI TRX `backend/Tests/Integration/TestResults/inventory-final-api-contract-20261213.trx`, run `544e2705-5e85-41d4-9ecb-8bc1cbb9af0e`; optional lifecycle TRX `backend/Tests/Integration/TestResults/inventory-final-optional-module-20261213-retry.trx`, run `2f3b8f4f-de92-49ad-97cd-0f062f9f7514`; POS/T27 TRX recorded under INV-18/T27 |
| T44 | Arabic/English desktop and mobile, scanner/keyboard, market wording, focus and result states work. | Existing real-stack browser matrix passed 14/14 across Arabic/English desktop/mobile, market wording, blind count and recovery. The final browser campaign verifies date defaults, lost-response receipt recovery, keyboard Enter scanner replay, and persisted stock effects; warehouse field visibility is verified separately. | No gap in the bounded documented browser/keyboard/localization oracle; human handling-time acceptance remains separate. | PASS (bounded real-browser coverage) | Prior 14/14 real-stack run; `inv-final-five-row-closure-20261214` Playwright 2/2 with inspected traces; `inv-closure-fast-retry-20261213` warehouse field coverage |
| T45 | Interrupted session/lost connection has durable state/retry without false success. | Consolidated real-stack run `inventory-final-runtime-cc6804` passed receipt and issue exact-payload replay after forced lost responses, dialog closure, and page reload; PostgreSQL before/after snapshots confirmed movement, valuation, accounting fact, journal and journal-line quantities/values unchanged. Transfer receipt after permission revocation was denied without changing custody, then recovered after regrant. API auth regression `inventory-final-auth-class-20261213` passed **5/5** for source/destination revocation, denied receipt and authorized recovery. | Process restart and other resources beyond these exact paths remain outside this bounded acceptance. INV-11/INV-14 rows reference this evidence rather than repeating these same missing-evidence claims. | PASS (bounded receipt/issue and transfer recovery paths) | Browser `inventory-final-runtime-cc6804` source `faac456f460ddb77cc4f943ecc00d32d1541e9b5`; API `inventory-final-auth-class-20261213` |
| T46 | Measure inputs/clicks/re-entry/confirmations/time for 1/20/100 lines; no repeated known fields/approvals. | All 12 real-stack automated UI cases passed: receipt 1/20/100 = 6/82/402 interactions, issue = 6/82/402, transfer = 8/102/502, count = 6/25/107; shared-field repetition is zero throughout. Each receipt/issue/transfer has one physical confirmation; counts have 1/1/2 durable entry saves and no final posting. Browser/API durations and persisted outcomes are recorded in Current Status. | The documented automated UI oracle is satisfied. Automated duration is not employee handling time; human measurement remains a separate operational acceptance activity. | PASS (bounded automated UI matrix 12/12) | `inventory-measurement-final-20261212`, `inventory-measurement-continuation-20261212`, `inventory-transfer-one-20261212` |
| T47 | Signed movement sum equals balances and valued entries reconcile to control balance/date/currency. | Current fresh PostgreSQL Inventory **32/32** ran `ReceiptReplayIssueAndBalanceUseRealPostgresAndCatalogConversions`: `Reconciled`, EGP, zero difference, equal Inventory/Ledger carrying value, signed valued history net quantity 1, and original/reversal lineage. TRX `backend/Tests/Modules/Inventory/TestResults/inventory-closure-t39.trx`. | Scale, period-lock and cross-owner valuation matrices remain open. | PASS (bounded) | Dirty candidate based on 763c55dfe0f93feb904765cdb5c231c79eb92045; no tested commit SHA |
| T48 | Concurrent operational/analytical reads use read-only snapshot, no expiry writes/blocking and bounded coverage. | Final disposable campaign `inventory-close-batch-final-20261214` passed Inventory read/receipt/issue concurrency and multi-variant coverage 2/2 plus real POS same-serial sale/read race 1/1. Inventory independently reconciled 20 − 6 + 2 = 16 with eight exact operations/movements/outbox entries and no read side effects. POS had exactly one economic winner while balance/history/summary readers observed only valid stock states. Existing expiry-read non-mutation and T46 query/command profile remain valid. | No remaining gap for the bounded read-only/concurrent correctness oracle. Extended capacity/latency certification is separately governed under IN33. | PASS (bounded concurrent read/write correctness) | `backend/Tests/Modules/Inventory/TestResults/inventory-inv17-t48-final-20261214.trx`; `backend/Tests/Integration/TestResults/inventory-t48-pos-read-final-20261214.trx`; test base `c2ea0034d71bf9e8995e9de2527d21debd763632` |

## IN00–IN35 canonical exit gates

| ID | Exact requirement | Current evidence | Missing behavior/evidence; executable action | Disposition | Tested source SHA |
|---|---|---|---|---|---|
| IN00 | ADRs approve ownership, optional architecture, Default Location, Movement/Balance, Reservation/On Hand, costing, valuation boundary and permanent history. | Canonical Module Pack and architecture decisions are present. | Reconcile ledger to each ADR and record no contradiction. | PASS (documented) | 62f83216be22c4e02bab505c591792923abbad81 |
| IN01 | business_inventory schema, FORCE RLS, tenant/entity-safe FKs, exact decimals, UUIDv7 and isolated tests. | Fresh migrations, RLS tests and architecture gates pass. | Final current-SHA migration/checksum rebind. | PASS (bounded) | 62f83216be22c4e02bab505c591792923abbad81 |
| IN02 | Activation supports simple Main Warehouse without configuring locations. | Fresh-tenant PostgreSQL/API activation and WarehouseOnly initialization pass; exact activation replay after TestServer restart retains one operation/audit. Final lifecycle regression passed 5/5 on disposable databases after 342 scripts / 29 manifests + Development Seed: entitlement revocation during Provisioning rejects final persistence; pre-completion revocation fails closed; stale lease cannot finalize; concurrent workers have one durable winner. | No remaining gap for the bounded activation, durable replay, revoked-entitlement and usable simple-warehouse oracle. Broader platform lifecycle scenarios remain outside this Inventory row. | PASS (bounded) | Tested source `dfbe5eb4821075880e0ffb4843e66c2131f9709a`; `platform-lifecycle-current-20261214.trx` run `267d57b5-9f0b-42a8-b7f0-d118905479e7`; `platform-lifecycle-followup-20261214.trx` run `e2223277-628b-4974-9ab8-ad57f4e0f440` |
| IN03 | WarehouseOnly, Locations and HierarchicalLocations work concurrently in one tenant. | Current migrated/seeded PostgreSQL oracle passed: WarehouseOnly hides the default location and rejects detail-location creation; Locations accepts a flat location; HierarchicalLocations accepts the four-level Room→Rack→Shelf→Bin tree; each mode receives stock with committed balances. Included in Inventory **32/32**, TRX `backend/Tests/Modules/Inventory/TestResults/inventory-module-r11.trx`. | Broader branch/entity authorization for all modes remains under T24/T26. | PASS (bounded) | Dirty candidate based on 763c55dfe0f93feb904765cdb5c231c79eb92045; no tested commit SHA |
| IN04 | Product profile controls stocked/non-stocked, quantity/lot/serial, valuation/costing and negative-stock policy. | Real Inventory PostgreSQL lifecycle tests verify non-valuated profiles, perpetual valuation and costing, quantity/lot/serial traceability, Disallow negative stock, Allow with condition creation/resolution, and AllowWithWarningAndPermission denial/authorized override. Focused browser evidence confirms nontracked items do not expose lot/serial fields; costing/UOM fixtures independently verify frozen snapshots. | None for profile-controlled stock, tracking, valuation/costing and negative-stock policy. | PASS | Inventory PostgreSQL `inventory-final-acceptance-inventory-20261213.trx` (16/16); profile negative-policy assertions in `ReceiptReplayIssueAndBalanceUseRealPostgresAndCatalogConversions`; browser mode/profile flow `inv-closure-fast-retry-20261213` |
| IN05 | Every confirmed quantity change creates immutable movement; no external direct write. | Fresh PostgreSQL opening import test proved each posted quantity line creates exactly one movement; the runtime `erp_app` session then attempted UPDATE and DELETE against a posted movement and both were rejected by the immutable-history trigger with SQLSTATE P0001, without changing operation/movement counts. Architecture ownership gates preserve module write boundaries. | None for the immutable movement and runtime-role write-denial invariant. | PASS (bounded) | `backend/Tests/Modules/Inventory/TestResults/inventory-opening-traceability-final-20261214.trx`; `backend/Tests/Architecture` 23/23 retained |
| IN06 | Current balance is strongly consistent and rebuildable. | Existing `inventory-final-in34-projection-20261213` repairs stale/missing projections, preserves reservations, rejects unsafe invocation and is idempotent; current PostgreSQL receipt/issue/count tests reconcile persisted balances to movement effects. | No gap for the stated projection/rebuild invariant; unrelated large-population query-plan work remains under IN31/IN33. | PASS (bounded balance consistency and rebuild) | `inventory-final-in34-projection-20261213`; current Inventory TRX supplements |
| IN07 | Base UOM normalization plus entered UOM/factor snapshot. | Current PostgreSQL factor-12 Catalog UOM oracle passes receipt, reservation, issue and return with factor 12 retained in history. | No gap for the stated frozen-factor oracle; owner-specific Sales/POS conversion cases remain under their own rows. | PASS (bounded frozen UOM snapshot) | `inventory-final-acceptance-inventory-20261213.trx`, source c774 |
| IN08 | Simple and advanced receipt workflows use the same movement truth. | Direct Inventory receipt and Purchasing PO receipt/credit workflows independently verify persisted Inventory movement truth, source identity, replay and financial effects through the same owned movement contract. The original requirement does not require identical documents or a side-by-side mutation. | None for the stated shared movement-truth contract. | PASS (bounded direct and Purchasing receipt paths) | Inventory PostgreSQL receipt batch suite; T29 `inventory-close-rem-20261213` |
| IN09 | Issue supports delivery, internal use, authorized manual issue, returns/scrap without Sales/Invoicing owning stock. | Generic Inventory issue persists an explicitly constrained purpose and includes it in idempotent intent; supported options are internal consumption, department use, samples and authorized manual issue. Independent owner contracts continue to own Sales delivery, Sales/POS returns, Manufacturing/Service consumption and Quality scrap. PostgreSQL verifies purpose on all batch lines, exact replay, changed-purpose conflict and no duplicate effects. | None for the supported issue and separate owner-return/scrap paths; Inventory does not claim ownership over Sales/Invoicing documents. | PASS (bounded generic and owner-owned issue paths) | `IssueBatchCommitsAtomicallyAndRejectsChangedDocumentReplay` focused PostgreSQL test; `inv-final-five-row-closure-20261214` browser issue persistence; T27/T28/T30/T31 and QA-27 owner evidence retained |
| IN10 | Instant and In-Transit transfers preserve quantity and exact history. | Existing PostgreSQL/browser multi-line transfer and partial receipt pass; T45 proves destination revocation leaves shipment InTransit and authorized recovery completes. Current clean-seed transfer authorization test passed. | No gap for the stated transfer custody/history invariant; broader route-read matrix is tracked under IN32. | PASS (bounded transfer conservation, custody and revocation) | T45 `inventory-final-runtime-cc6804`; current auth clean-seed TRX; earlier transfer PostgreSQL/browser IDs retained |
| IN11 | Optional reservations prevent accidental over-reservation under concurrency. | Fresh PostgreSQL reservation race admits one of two competing reservations, leaves on-hand 1 and reserved 1; expiry/read no-write cases are also executed. | Process-restart/recovery and complete owner-source reservation lifecycle remain open. | PASS (bounded) | 62f83216be22c4e02bab505c591792923abbad81 |
| IN12 | Product/warehouse/location/lot/serial/document/as-of history is queryable. | PostgreSQL history cases verify product/warehouse/location/lot/date filters, signed entries and stable cursor continuation. The current real browser also reads persisted serial history and loads all 26 lot movements across the 25-row detail page plus continuation in a second session; API lineage assertions retain the source-document identities. | None for history queryability in the supported filters; resource authorization remains tracked separately under T25/T26/IN32. | PASS (bounded history filters, pagination and second-session detail) | Inventory PostgreSQL `ReceiptReplayIssueAndBalanceUseRealPostgresAndCatalogConversions`; Playwright 1/1 `inv-group-a-trace-pages-20261213`; 30-row export `inv-export-pages-20261213` |
| IN13 | Lot quantities, expiry and traceability are exact. | PostgreSQL verifies lot quantity conservation through receipt/issue, expiry guards and authorized scrap disposal (QA-27 2/2); the latest browser confirms persisted lot and serial movement detail and source-module attribution across a second session. | None for the documented lot/expiry/traceability oracle; owner return lineage is separately evidenced under T27/T29/T30/T31. | PASS (bounded lot and serial traceability, expiry and custody) | `inventory-final-qa27-20261213`; Playwright 1/1 `inv-group-a-trace-pages-20261213`; owner return evidence retained |
| IN14 | One serial cannot exist/issue twice; lifecycle is queryable. | Current PostgreSQL Catalog-backed acceptance creates a pending-receipt serial, persists identity, receives/reserves/issues it once, reads `Issued` with no current warehouse/location, rejects a second issue, and proves concurrent duplicate creation admits exactly one. | No gap for the specified serial identity/lifecycle invariant; broader owner-document history authorization remains under IN12/IN32. | PASS (bounded serial uniqueness and lifecycle) | `inventory-final-acceptance-inventory-20261213.trx`, source c774 |
| IN15 | Available/Hold/Damaged statuses preserve On Hand without a separate truth. | Current PostgreSQL hold/release and held/damaged availability tests preserve total on-hand while changing only free availability; retained T11 verifies damaged transfer receipt remains unavailable and outstanding custody is retained. | No gap for the stated status/quantity invariant; status permission variants remain separately tracked. | PASS (bounded status conservation) | Current `inventory-final-acceptance-inventory-20261213.trx`; T11 retained prior identity |
| IN16 | Physical count supports simple, scoped and live operation without global freeze; movement reconciliation must be deterministic at snapshot and line-observation boundaries. | Current PostgreSQL tests prove unique complete snapshot lines, selected-location scope, post-snapshot movement reconciliation, zero variance without movement, blind/approval controls and policy/cutoff behavior; prior 1,000-position real count and browser evidence remain valid. | No gap for the bounded count snapshot/observation and scoped workflow; additional stress/concurrency timing remains under IN33/T40. | PASS (bounded scoped count and movement reconciliation) | Current `inventory-final-acceptance-inventory-20261213.trx`; prior 1,000-position/browser identities retained |
| IN17 | Adjustments always leave movement/reason/approval history. | PostgreSQL adjustment test verifies exactly one audit record for `adjustment.requested`, `adjustment.approved`, and `stock.adjustment_confirmed`, attributed to the actual creator/independent approver. Browser `adjustment queue supports independent approval, posting, refresh, and stock reconciliation` verifies independent approval, one posted operation/movement, reload-persistent Posted state, and the exact available-quantity delta. | None for the bounded adjustment audit/history lifecycle. | PASS (bounded immutable audit, independent approval, posted movement and reload) | `inventory-adjustment-opening-20261214.trx`; Playwright runtime `inventory-adjustment-browser-accepted2-20261214` |
| IN18 | Opening quantity/value and traceability imports are idempotent. | Fresh migrated/seeded PostgreSQL test `OpeningBatchImportsLotAndSerialTraceabilityExactlyOnceOnReplay` passed 1/1 in disposable run `inventory-opening-traceability-pass-20261214`: two opening lines imported a lot quantity of 2 and a serial quantity of 1, validated with no pre-post stock effects, rejected a changed serial identity, posted exactly two movements, persisted lot quantity and serial OnHand/location state, then replayed create and post without additional operations or movements. The separate valued-opening oracle independently reconciles the expected EGP 29.00 to Inventory valuation and Ledger. | None for quantity, value, traceability identity, and replay under the documented opening workflow. | PASS (bounded) | `inventory-opening-traceability-pass-20261214` 1/1; valued opening `inventory-valued-opening-20261214.trx`; canonical disposable run cleanup completed |
| IN19 | Valuation entries separate quantity and value truth. | Final T30 `inventory-d14-t30-final2-20261213` passed 1/1 with persisted quantity/value reads, D13 order isolation, actual output valuation, nonempty Inventory/Ledger facts and journals, and exact owner-fixture reconciliation. | Other owner integrations, currencies and full cross-module financial matrix remain. | PASS (bounded Manufacturing/Inventory workflow) | Worktree from `ed06aded970998cfe065b131177da5d671259222`; final commit recorded at delivery |
| IN20 | Moving Average costing uses approved layer-consumption, carrying-value, and average-cost semantics. | Bounded golden vector 10@5 + 10@7 → issue 12 proves 72 consumption, 48 carrying value, and average 6. | Property/scale workload and actual Inventory/Ledger reconciliation remain open. | PASS (bounded vector only) | 62f83216be22c4e02bab505c591792923abbad81 |
| IN21 | FIFO costing uses approved oldest-layer consumption and remaining-layer value. | Bounded golden vector 10@5 + 10@7 → issue 12 proves 64 consumption, 56 carrying value, and 8 units in the 7-cost layer. | Property/scale workload and actual Inventory/Ledger reconciliation remain open. | PASS (bounded vector only) | 62f83216be22c4e02bab505c591792923abbad81 |
| IN22 | Inventory emits semantic Facts; Ledger creates Journal Entries. | Final-source fresh Inventory fixture passed **1/1** and asserted `InventoryReceiptValued`/`InventoryIssueValued` facts, matching Ledger roles and outbox evidence. | Owner output/receipt matrix remains open. | PASS (bounded) | 0dd6a8b5ac67b24896b2aed3cd51bb75bbd3c9e7 |
| IN23 | Carrying value reconciles to GL control balance. | Final T30 `inventory-d14-t30-final2-20261213` asserts exact fixture-level Inventory/Ledger reconciliation with required nonempty facts/journals and expected roles/amounts; D14 +1/-1 EGP source adjustments and reversal are independently checked against PostgreSQL state. | Period and multi-currency reconciliation matrix remains open. | PASS (bounded) | Worktree from `ed06aded970998cfe065b131177da5d671259222`; final commit recorded at delivery |
| IN24 | Cost correction/revaluation never rewrites original Movement. | Final T30/D14 PostgreSQL oracles verify effective-date rejection, independently approved source compensation, pending/stale correction recovery, unchanged original movement counts, exact residual/carrying value and posted correction events. The real-stack D14 browser acceptance independently checked a +1.25 EGP correction, one posted fact/journal, balanced journal lines and unchanged physical quantity. | None for the stated immutable-movement invariant. Historical recalculation remains outside the supported correction policy. | PASS (bounded current-state correction/reversal) | `inventory-d13-d14-final3-20261213`; D14 browser run `inventory-adjustment-browser-accepted2-20261214` |
| IN25 | Backdating/period locks are deterministic and controlled. | Final T30 rejects current-state value correction dated before an already-posted later valuation; T33 passed in `inventory-d13-d14-final3-20261213`; existing bounded closed-period rejection/next-period reversal evidence remains at its original run identity. The new browser flow posts only at the current business date. | Broader owner/currency/date-boundary matrix remains. | PASS (bounded date and period controls) | Current browser candidate based on `ecc9e86fc7300fcbcffc8f5eabba44f3d38b4938`; final commit in delivery report |
| IN26 | Putaway is optional and independently OFF/ON per warehouse; disabled receipts use selected/default location without extra workflow. | Added default-off per-warehouse `putaway_enabled`, version-checked manage API, audit/outbox event, suggestion filtering, and Arabic/English controls. `inventory-final-in26-browser-20261213` passed the real browser flow on 339 scripts/29 manifests + Development Seed: disabled default, enable, suggestion present, disable, suggestion absent; no receipt workflow step was introduced. | Migration upgrade/fresh-install compatibility and scoped-policy authorization remain part of the broader matrix. | PASS (bounded toggle/suggestion behavior) | Worktree based on `ef98adc5f721edc3c3331dd222c8941bb11f711b`; no commit SHA yet |
| IN27 | Optional Picking disabled mode gives clear source instructions when enabled. | `warehouse.picking_enabled` is forward-only/default-off; create/read returns policy/version; manage route uses optimistic version and permission; suggestions exclude disabled warehouses while direct issue remains supported. `inventory-final-in27-browser-retry-20261213` passed real browser/API/DB: isolated warehouse, lot-tracked receipt, no suggestions by default, exact suggestion after enable, none after disable, then direct issue persisted on-hand 2 from 3. The screenshot `artifacts/inventory-implementation-20261208/screenshots/22-warehouse-picking-enabled-ar.png` was inspected. Current source TypeScript, architecture fixtures and localization passed. | Scoped warehouse authorization/revocation and the full pick/dispatch workflow remain outside this exact oracle. | PASS (bounded optional-picking policy behavior) | Worktree based on `ef98adc5f721edc3c3331dd222c8941bb11f711b`; no commit SHA yet |
| IN28 | Product/location/lot/serial scan flows are validated. | PostgreSQL acceptance resolves product, location, lot and serial codes; session-wide count scan resolves across positions, rejects ambiguous identities, and exact request replay does not increment twice. In the final authorization run, a branch-scoped actor's attempt to resolve a code under another legal entity returned 403. | None for supported product/location/lot/serial identity resolution, session-wide ambiguity and cross-entity scan authorization. | PASS (bounded scan identity and scope) | `backend/Tests/Modules/Inventory/TestResults/inventory-final-20-line-replay-20261214.trx`; `backend/Tests/Integration/TestResults/inventory-final-auth-restart-20261214.trx` 2/2; browser scan/replay evidence retained |
| IN29 | Replenishment suggestions do not mutate stock until confirmed. | No new replenishment engine is in scope; normal receipt, issue, transfer, putaway and picking paths remain supported without implicit stock mutation. Existing suggestion reads are non-mutating. | Product Owner-approved scope deferral recorded as D16; it is non-blocking to unrelated Inventory engineering and is not reported as PASS. | OWNER-APPROVED DEFERRED (non-blocking capability) | D16; existing suggestion-read and confirmed-movement evidence |
| IN30 | Sales/Purchasing/Invoicing/POS integrate through contracts only. | Separate real owner fixtures collectively prove the governed contracts: Sales physical return/fulfillment (T27), Purchasing receipt/supplier credit (T29), POS factor-12 stock sale/return (T28), Manufacturing material/output (T30/T33), Service issue/return (T31), mixed unit/currency reconciliation (T34), and architecture/API drift gates. Separate fixtures satisfy independent owner workflows; a single combined mega-scenario is not required by the canonical oracle. | None for the stated contract-boundary and source-lineage integration scope. | PASS (bounded cross-owner contract acceptance) | T27–T34 real PostgreSQL owner runs listed in their rows; Architecture 23/23 and API drift 64 paths |
| IN31 | Reports are paginated/indexed and have no N+1. | Server-generated authorized CSV streams 30 persisted movements over two 25-row repository pages; posted count variance is paged; the indexed stock-history plan remains recorded in T46/IN33. Sales availability now resolves UOMs as a batch and uses one grouped stock query per page instead of a per-product read loop; the final real PostgreSQL batch/coverage oracle passed 2/2 with T48. | No remaining gap for the supported paginated/export and batched owner-read behavior. Million-scale/extended capacity remains explicitly deferred; no production capacity claim. | PASS (bounded paginated and batched reads) | `inv-export-pages-20261213`; `inv-closure-fast-20261213`; `inv-closure-fast-retry-20261213`; `backend/Tests/Modules/Inventory/TestResults/inventory-inv17-t48-final-20261214.trx`; T46 profile retained |
| IN32 | Warehouse/cost/adjustment/count permissions and audit pass. | PostgreSQL/API tests verify branch/entity scope, separate cost permission and response redaction, valuation-export denial, transfer source/destination roles and revocation, count-post reauthorization, approved-only variance export, and no stock effects on denied actions. Real-browser adjustment approval/post/reload verifies independent approval, persisted Posted state, one movement and an audit event; blind-count approval/post evidence remains valid. | None for the specified warehouse/cost/adjustment/count authorization and audit controls. | PASS (bounded required controls) | `inventory-auth-platform-regression-20261214.trx` 5/5; adjustment browser `inventory-adjustment-browser-accepted2-20261214` 1/1; count/transfer/ledger TRXs retained in the cited rows |
| IN33 | Benchmarks include high volume, hot SKU, bounded multi-line operations, races, large count, rebuild, broker outage and Ledger rollback. | Existing T40/T46 bounded concurrency/workload evidence and 12/12 automated UI interaction matrix remain valid; browser duration is not human handling time. Ledger rollback, forced-RLS/no-bypass and cross-tenant/entity tests passed 11/11 on `inventory-close-final2-20261213`. Million-scale and extended capacity certification are explicitly Product Owner-deferred and are not claimed as passed. | Deferred capacity certification is excluded by the approved scope; separately executable bounded-performance gaps remain only where individually identified in other rows. | OWNER-APPROVED DEFERRED (extended capacity) | Ledger TRX `backend/Tests/Modules/Ledger/TestResults/inventory-close-ledger-rollback-rls-final-20261213.trx`; existing bounded-workload run identities; Product Owner capacity deferral |
| IN34 | Executable recovery runbooks for projection/value mismatch, transfer, opening failure, supported recalculation/rebuild and RLS; no manual SQL stock correction. | Published runbook commands map to executable supported recovery capabilities: projection mismatch/missing-row rebuild preserves reservations; transfer custody/replay/revocation, opening retry, Worker redelivery, D14 current-value correction, and Ledger rollback/forced-RLS/no-bypass/cross-scope drills have exact retained evidence. Recalculation is reconstruction from immutable movement facts; historical-cost restatement is outside the supported correction policy. | No gap for the documented supported recovery scope. No manual SQL stock corrections or unsupported historical-cost engine are required. | PASS (supported executable recovery paths) | `backend/Tests/Modules/Ledger/TestResults/inventory-close-ledger-rollback-rls-final-20261213.trx`; exact projection/transfer/opening/Worker/D14 run identities retained in manifest and Current Status |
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

