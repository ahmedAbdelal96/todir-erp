# Inventory Operational Excellence — Current Status

The 2026-12-15 status below is authoritative. Later dated sections are retained
as historical evidence snapshots and may describe dispositions that were
subsequently superseded.

## Resumed integrated closure — 2026-12-15

Current repository source is `6817dd3d9a3d70229b3f64f15c2c782db38a9c2d`;
`dev` matched `origin/dev` at review. The individual 112-row ledger reconciles
to 109 PASS, one approved non-blocking IN29 deferral, one Product Owner-deferred
IN33 extended-capacity item, and human IN35 acceptance required. There are no
remaining executable engineering gaps in the approved scope. Each PASS row
retains its exact evidence/run and tested-source identity; this is not a claim
that all historical cases were rerun together at the current SHA.

- The latest shared Inventory/backend source was exercised by the accepted
  Inventory Intelligence real-stack campaign: Inventory PostgreSQL 47/47,
  Analysis 73/73, Sales 2/2, focused owner-source/read oracles 1/1 each, and
  real browser/API/Worker/PostgreSQL 2/2. Logs and run identifiers are in
  `../enterprise-analysis/evidence/inventory-intelligence-20261215/`.
- Focused shared navigation/permission/route verification passed 44/44 after
  the route updates: access, destination consistency and permission-manifest
  audit tests. Command and scope are recorded in the checkpoint.
- The final five-row operational closure remains the local run
  `inv-final-five-row-closure-20261214`, tested at
  `df37576684d2644d87e2d2d1d5d1395a0f3df3f4`; per-row ledger evidence preserves
  other exact source identities. No unchanged operational regression campaign
  was repeated in this acceptance reconciliation.
- IN29 remains a governed deferral; no new replenishment engine is in scope.
  IN33 million-scale and extended capacity certification are Product
  Owner-deferred and not passed. IN35 needs explicit human operational
  sign-off. Automated UI interaction measurements are not human handling-time
  measurements.
- Operational engineering status: **READY FOR EXPLICIT OPERATIONAL
  ACCEPTANCE**. Production certification and `MODULE COMPLETE` are not claimed.

The Product Owner's acceptance of Inventory Intelligence at
`6817dd3d9a3d70229b3f64f15c2c782db38a9c2d` closes that separate correction
mission only.

## Final bounded acceptance continuation — 2026-12-14 (historical evidence)

Tested source commit: `df37576684d2644d87e2d2d1d5d1395a0f3df3f4`.
The remaining five executable rows are reconciled to PASS; current ledger
status is **109 PASS / 0 PARTIAL / 1 OWNER-APPROVED DEFERRED** among 110
engineering rows. This closes the defined bounded engineering acceptance
queue, not the Inventory module or human acceptance gates.

- One disposable PostgreSQL runtime `inv-final-five-row-closure-20261214`
  applied 345 ordered scripts / 31 manifests plus Development Seed. Real-stack
  Playwright passed 2/2: one/multi-line receipt and issue recovery, then
  lost-response Enter-key barcode scan replay. Stock, carrying value, facts,
  journals, source purpose and replay non-duplication were checked; test traces
  were inspected and the owned container/bind directory were cleaned.
- Inventory issue batches now accept optional `purposeCode`; the server
  validates the four supported manual purposes, defaults legacy callers to
  `AuthorizedManual`, persists the purpose on each operation, and binds it into
  the stable request fingerprint. OpenAPI, frontend request types, Arabic and
  English copy, recovery storage, PostgreSQL replay checks and real-browser
  persistence checks agree.
- All Inventory date defaults now derive the selected legal entity's business
  timezone from session context. The formatter unit test passed 11/11,
  including fixed UTC vectors for `Africa/Cairo` and `America/New_York`; the
  real-stack receipt checked both default dates against the active entity zone.
- Frontend/root TypeScript, frontend architecture fixtures/localization,
  production Vite build, API contract and drift checks passed. Debug API build
  passed with zero warnings/errors. The focused POS repeated-read performance
  test passed 1/1 after its test fixture provisioned a valid signed POS
  entitlement; existing POS functional/source evidence was reused.
- Deferred boundaries remain: IN29 is separately governed, extended capacity
  certification is Product Owner-deferred, and IN35 requires human operational
  acceptance. No production certification or `MODULE COMPLETE` claim.

## Superseded checkpoint — before final five-row closure

The candidate starts at `f635d790534c26e9f41113a63d92d2e8da094e5a` and the
verified implementation/test candidate was pushed as
`ec0800483f0c95c85b8b75938c9dc6bf0f334cad`. The final manifest/checksum
reconciliation is documentation-only; no implementation or test source changed
after the listed verification.
Product Owner small-fixture guidance was followed and existing
large-volume/UI measurements were reused without rerunning.

- Platform lifecycle: fresh-tenant PostgreSQL/API acceptance passed 1/1 in
  `FreshTenantModuleActivationReplaysAfterHostRestartAndHonorsEntitlementRevocation`;
  the seeded platform regression passed 29/29 in
  `inventory-platform-regression-20261214.trx` after 341 ordered migrations /
  29 manifests. It verifies activation/go-live, exact replay after host
  restart with one durable operation/audit, usable WarehouseOnly creation,
  and POS entitlement revocation denied without ghost state. Core passed
  103/103; IntegrationTests Release build passed with 0 warnings/errors.
  The final lifecycle source was then retested on two disposable PostgreSQL
  runtimes: 5/5 focused lifecycle cases passed after 342 ordered scripts / 29
  manifests plus Development Seed. Run IDs are `267d57b5-9f0b-42a8-b7f0-
  d118905479e7` (2/2: fresh-tenant replay/revocation and revocation during
  final persistence) and `e2223277-628b-4974-9ab8-ad57f4e0f440` (3/3:
  pre-completion revocation, stale-lease rejection and one concurrent durable
  winner). The in-flight revocation oracle reproduced a real defect: activation
  could persist after entitlement changed during Provisioning. Final
  persistence now checks the captured entitlement version and signed module
  membership for every purchasable activation outcome, including
  AwaitingGoLive. TRXs:
  `backend/Tests/Integration/TestResults/platform-lifecycle-current-20261214.trx`
  and `platform-lifecycle-followup-20261214.trx`.
- Adjustment lifecycle: real API/Chromium passed 1/1 in disposable runtime
  `inventory-adjustment-browser-accepted2-20261214`. A distinct approver
  approved and posted the seeded lot adjustment; reload showed Posted, one
  operation/movement, and the independently checked +1 Available quantity.
  PostgreSQL adjustment acceptance asserts one request, approval and posting
  audit event. Arabic/English queue screenshots were inspected at
  `artifacts/inventory-implementation-20261208/screenshots/inventory-adjustment-queue-business-context-{ar,en}.png`.
- Valued opening: the independent seeded fixture passed 1/1 in
  `inventory-valued-opening-20261214.trx`: 4 × EGP 7.25 = EGP 29.00, one
  valuation/fact/journal, exact debit/credit and zero fixture reconciliation
  residual. An earlier combined run's wrong-product fixture failed; it is
  superseded by this corrected independent test, not counted as a pass.
- Final focused Inventory PostgreSQL verification passed 3/3 on fresh
  disposable runtime `inventory-financial-followup-20261214` (342 ordered
  scripts / 29 manifests + Development Seed). It asserted the independently
  calculated EGP 29.00 opening value through Inventory and Ledger, adjustment
  creation/approval/post audit actors plus cutoff/replay behavior, and the
  transfer conversion snapshot after a Catalog conversion change. TRX run
  `a12c498d-44c1-4219-a242-c2c80c896b40`:
  `backend/Tests/Integration/TestResults/inventory-financial-followup-20261214.trx`.
- Frontend navigation tests passed 27/27, frontend/root typecheck passed, API
  contract validation passed (Platform 66 / Inventory 70 paths), generated
  API drift passed (66 paths), migration policy validated 344 SQL files, and
  ArchitectureTests passed 23/23. After the entitlement fix, both focused
  platform lifecycle campaigns rebuilt IntegrationTests in Release and passed
  5/5 on PostgreSQL. Frontend TypeScript passed after the latest UI changes.
- A new real-stack, seeded disposable browser case passed 1/1 in
  `inventory-t25-cost-export-20261214` (342 ordered scripts / 29 manifests).
  The cost-restricted warehouse clerk completed a receipt with one persisted
  movement and +1 available quantity, saw no cost/currency fields, and the
  receipt response and balance/history CSV exports disclosed no valuation.
  Valuation read/export returned 403. Existing API evidence verifies that
  value-correction creation is unauthorized and creates no correction row.
  The final posted Arabic screenshot was inspected; the exact test container
  and bind directory were absent after runner cleanup.
- Focused navigation verification passed 21/21, including the platform
  settings operability/permission assertion; frontend `pnpm run typecheck`
  passed after the final E2E source changes.
- Final frontend Release build passed (`pnpm --dir frontend build`, Vite
  transformed 2,410 modules); it emitted the existing large-chunk advisory but
  exited successfully. `pnpm run architecture:frontend` and final typecheck
  also passed after the Inventory selection/E2E edits.
- After the last UI test edit, real-stack Playwright test `counting persists
  inline batch entry across refresh` passed 1/1 in disposable runtime
  `inventory-count-default-final2-20261214`. `.last-run.json` reports
  `passed` and no failed tests. The inspected screenshot
  `artifacts/inventory-implementation-20261208/screenshots/22-count-warehouse-choice-required-ar.png`
  shows no arbitrary warehouse selection and no location field before the
  warehouse choice. The runner's container and owned bind directory were
  absent after completion.
- Inventory authorization/restart tests passed 2/2 in
  `inventory-auth-restart-final-20261214`: after destination permission
  revocation, receipt was denied, a newly created host still reported Shipped
  with zero received, and authorized recovery succeeded. Exact replay and
  changed-payload recovery passed for 20-line receipt/issue/transfer in 3/3
  tests on `inventory-20-line-replay-final-20261214`, including partial then
  final destination receipts. Cross-entity scan resolution is included in the
  authorization run and returned 403.
- Evidence mapping closes INV-18 using the accepted POS factor-12 source/return
  fixture plus the real Sales oracle's 1,000 EGP `UnknownLegacyOrigin` amount
  retained in its 2,200 EGP total; T36, T38 and IN28 are closed using the
  just-described restart, replay and scan-scope acceptance. Current ledger:
  **104 PASS / 5 PARTIAL / 1 OWNER-APPROVED DEFERRED** of 110 engineering
  rows. Remaining executable PARTIAL IDs are INV-26, INV-28, T28, T44 and
  IN09; IN33 extended capacity is explicitly deferred, not passed.
- Final local platform acceptance on the current worktree passed 2/2 in
  disposable run `platform-activation-industry-final-20261214` after 344
  ordered scripts / 31 manifests and Development Seed. The fresh-tenant API
  case proved durable activation replay after host restart, changed-payload
  conflict, entitlement revocation without a ghost operation, go-live, and
  successful Inventory warehouse creation/read. The second case proved that
  industry profile listing fails closed for missing entitlement and unauthorized
  entity scope. `IntegrationTests.csproj` Release build passed with 0 warnings
  and 0 errors after the current platform module source changes.
- Opening traceability import now passes its exact canonical IN18 oracle:
  `OpeningBatchImportsLotAndSerialTraceabilityExactlyOnceOnReplay`, 1/1 in
  final run `inventory-opening-traceability-final-20261214` after 345 ordered
  scripts / 31 manifests + Development Seed. Lot quantity 2 and serial
  quantity 1 posted exactly two movements; changed trace identity conflicted;
  create/post replay produced no additional effects. The same test proves the
  runtime role cannot UPDATE or DELETE a posted movement (SQLSTATE P0001).
  Together with the independent EGP 29.00 valued-opening result, IN18 and IN05
  are PASS.
- Fresh-tenant Inventory initialization and alternate-UOM movement are now
  proven in real PostgreSQL/API acceptance. The existing fresh-tenant lifecycle
  test was extended to create the tenant's EA and carton units and a new Catalog
  product, initialize Ledger and its open fiscal periods, configure a
  StockTracked Inventory profile, and post 3 cartons at factor 12. The persisted
  movement snapshot is 3 entered / 12 factor / 36 base, and the independent
  stock balance is 36. Release IntegrationTests build passed 0 warnings/errors;
  test passed 1/1 in disposable run `inv-uom-final-20261214` after 345 scripts /
  31 manifests + Development Seed. TRX:
  `backend/Tests/Integration/TestResults/fresh-tenant-uom-accepted-final-20261214.trx`.
  Disposable container and bind directory cleanup completed. INV-07 is PASS.
- INV-10 is reconciled to PASS using the cost-restricted browser receipt/export
  and denied valuation access, D14 unauthorized/authorized write evidence, T34
  foreign-currency rejection, and T07 non-valuated behavior.
- The current disposable integrated campaign `inventory-platform-closure-20261214`
  passed the opening traceability/immutability test 1/1 and platform fresh
  activation/profile-security tests 2/2 on one migrated/seeded database (345
  ordered scripts / 31 manifests). TRXs:
  `backend/Tests/Modules/Inventory/TestResults/inventory-opening-traceability-final-20261214.trx`
  and `backend/Tests/Integration/TestResults/platform-activation-industry-final-20261214.trx`.
  IntegrationTests Release build passed 0 warnings/errors; runner removed its
  owned container and bind directory.
- The previously reported **95 PASS / 15 PARTIAL** and later **100 PASS / 10
  PARTIAL** counts are historical snapshots superseded by the current
  **104 PASS / 5 PARTIAL / 1 OWNER-APPROVED DEFERRED** disposition above.
  IN29 remains a separately governed non-blocking
  deferral; approved extended-capacity work remains deferred; IN35 remains
  human operational acceptance.
- Final focused Release builds passed for InventoryTests and IntegrationTests
  with 0 warnings/errors. On one local disposable PostgreSQL runtime,
  `inventory-close-batch-final-20261214` applied 345 ordered scripts / 31
  manifests plus Development Seed, then passed the Inventory multi-variant
  coverage and concurrent receipt/issue/read cases **2/2**, and the POS
  concurrent checkout/read case **1/1**. Expected stock reconciled as
  20 - 6 + 2 = 16; POS had exactly one economic winner. Exact TRXs:
  `backend/Tests/Modules/Inventory/TestResults/inventory-inv17-t48-final-20261214.trx`
  and `backend/Tests/Integration/TestResults/inventory-t48-pos-read-final-20261214.trx`.
  The runner removed its owned container and bind directory; the pre-existing
  `accept-w1-final-config-both-owners-20261214` container was preserved.
- INV-17, INV-27, T48, IN31 and IN34 are now reconciled to PASS using the exact
  batched read, accumulated unmocked owner journeys, concurrent read/write,
  paged export/index and supported recovery evidence recorded in the Ledger.
  A Sales request is internally split into pages of at most 500 variant IDs;
  this is a query batch size, not a production request limit.
- Sales and Collections baselines were not rerun because their implementation
  was unchanged.

The manual reservation source/history replay path and supported mixed-currency/
date-aligned valuation reconciliation are now closed as INV-09 and INV-24.
The reservation browser acceptance passed 1/1 on a fresh local disposable
runtime `inventory-reservation-ui-20261214` (341 ordered scripts / 29 manifests
+ Development Seed). The server committed the first request while the browser
lost its response; after dialog closure and page reload, exact replay retained
one reservation and one availability effect, changed payload returned 409,
and the UI showed a localized manual source label without source UUIDs. The
owned API/Worker/Vite services and disposable container/bind data were cleaned.
Frontend typecheck, Inventory slice 13/13, architecture/fixture checks and
localization verification passed after this test correction.

The affected Inventory authorization regression then passed **5/5** after the
platform lifecycle changes in disposable runtime
`inventory-auth-regression-20261214` (341 migrations / 29 manifests + seed).
It covered branch-scoped read/export, cross-entity denial, valuation redaction,
transfer source/destination authorization and revocation, and count post
reauthorization. TRX:
`backend/Tests/Integration/TestResults/inventory-auth-platform-regression-20261214.trx`.
This evidence closes INV-02 truthful lineage, INV-11 supported command replay,
INV-14 scoped transition authorization, T26 bounded cross-scope/revocation,
IN04 profile policy, and IN32 required warehouse/cost/count/adjustment
authorization and audit controls. Remaining partial rows are not
waived or inferred from these grouped tests.

Final status: **NOT_COMPLETE**. The remaining engineering rows are not waived;
their exact gaps remain in the Closure Ledger. No production certification or
MODULE COMPLETE claim is made.

## Accelerated acceptance update — current, 2026-12-13

This block supersedes older opening claims where they conflict. The candidate
started at `249877aed3ffbb9207d500007cb7105d01e15c5e` (`origin/dev`). The
Product Owner's small-fixture direction was applied; prior accepted evidence
and the approved capacity deferral were preserved.

- Focused Release builds passed: IntegrationTests (0 warnings/errors),
  InventoryTests (0 warnings/errors), plus Debug API and AnalysisWorker
  builds (0 warnings/errors). Frontend `pnpm run typecheck` passed.
- Fresh disposable runtime `inv-closure-fast-20261213` applied 339 ordered
  scripts / 29 manifests and Development Seed. Four selected Integration
  cases passed; the count-export test initially failed only because the test
  expected `-1` while the correct CSV represented it as `-1.000000`. A second
  fresh run `inv-closure-fast-retry-20261213` reran that exact test and passed
  1/1. The unique focused API cases therefore passed 5/5 after the targeted
  assertion correction. Both disposable runs cleaned their owned container
  and bind storage.
- Purchasing promised-date acceptance passed 1/1: an approved PO without a
  supplier promise keeps `ExpectedDate` null, preserves the PO/line identity,
  and does not infer a delivery date from order creation. INV-25 is now PASS
  for that stated invariant.
- The branch authorization/export test passed 1/1 for in-scope balance,
  history and trace exports; out-of-scope exports, valuation export without
  cost permission, count variance export without approval, and cross-entity
  balance access were denied. Authorized variance export rejects pending
  counts and returned the persisted -1 quantity variance after posting.
- Export continuation passed 1/1 in fresh disposable runtime
  `inv-export-pages-20261213`: an authenticated branch actor received all 30
  persisted receipt movements through a CSV streamed using 25-row pages; every
  row retained the independently checked source-document identity. No export
  population cap was added. This covers the small-paging oracle, while
  query-plan/N+1 evidence remains open.
- Real-stack Chromium Playwright passed 2/2 on the retry runtime: comparative
  WarehouseOnly/Locations field visibility and a real receipt workflow with
  distinct operational/posting dates, multi-line exact replay, and persisted
  receipt/issue effects. Receipt UI actions measured 6 for the one-line receipt
  and 12 for the two-line receipt; the issue used 10. Browser elapsed time
  includes automated waits and API work and is not employee handling time.
  Fresh screenshots `16`, `17`, and `18` were opened and inspected under
  `artifacts/test-results/inv-closure-fast-retry-20261213/screenshots/`.
- Inventory CSV closure unit cases passed 6/6. The serializer fixture uses 30
  rows per the approved test-size guidance; no production row cap was added.
- A fresh seeded real-stack run `inv-group-a-trace-pages-20261213` passed the
  lot/serial receipt, issue, detail and history journey 1/1 after the UI
  correction. It used 339 ordered scripts / 29 manifests + Development Seed.
  The browser asserted lot quantity 2 received then 1 issued, a serial's
  PendingReceipt → OnHand → Issued lifecycle, and persisted history in a second
  session. It added 24 small receipt movements to prove 26-history pagination
  across 25 + 1 rows. Arabic screenshots of both detail modals were inspected.
- The detail modal now loads real owner history with signed quantities, dates,
  movement type, source module and legacy reference when supplied; it paginates
  older entries, shows loading/error/retry/empty states, and does not display
  source UUIDs. The serial lifecycle displays its translated current status;
  RTL negative quantities are direction-isolated. This corrected the prior
  static placeholder history and false `Available`/untranslated status.
- The ledger is now **78 PASS / 32 PARTIAL** across the 110 engineering rows.
  Exact accumulated evidence closed INV-01, INV-04, INV-20, INV-21, T37, IN08,
  IN12, IN13 and IN30. Group A–G still have individual open requirements;
  their row-level gaps remain in the Closure Ledger. IN29 remains a separately governed non-blocking
  deferral, million-scale/extended certification stays explicitly deferred,
  and IN35 remains human operational acceptance. Overall status:
  **NOT_COMPLETE**. No module completion or production certification claim.

## Previous bounded acceptance update — historical, 2026-12-13

This section supersedes older opening claims about the 44 remaining rows.
Baseline `4ae3acd3fce96a90e47d2b5ae7f19fc88b388d10` matched `origin/dev`.
The 66 accepted rows remain intact. No UI, migrations, seed, or public HTTP
endpoints changed; the POS correction is within the existing internal owner
contract. Sales/Collections oracle and accepted evidence are preserved.

- IntegrationTests and InventoryTests Release builds passed with 0 warnings/errors before the final adjustment/concurrency test additions; after them, InventoryTests Release build passed with 0 warnings/errors and the combined PostgreSQL run passed 2/2.
- Transfer conversion acceptance `TransferKeepsCatalogConversionSnapshotAfterLaterCatalogChange` passed 1/1 on `inventory-transfer-conversion-20261213` after 339 ordered scripts / 29 manifests + Development Seed. The persisted factor-12 transfer snapshot remained 12 base units after Catalog changed its effective conversion to factor 24. TRX: `backend/Tests/Modules/Inventory/TestResults/inventory-transfer-conversion-20261213.trx`.
- Final POS/Sales UOM regression passed 2/2 on `inventory-uom-owner-final-20261213`, same migration/seed set. The new factor-12 POS test verifies one BOX reserved as 12 base units, one issue movement (entered 1, factor 12, base 12), and a completed physical return with the same conversion snapshot and original sale-line lineage; the existing T27 Sales fulfillment/return test also passed. TRX: `backend/Tests/Integration/TestResults/inventory-44-uom-owner-final-20261213.trx`.
- Corrected POS to reserve the resolved base quantity and pass the actual Catalog factor snapshot through the Inventory owner contract. This was a demonstrated defect; Inventory records the authoritative entered quantity, factor and base quantity. Only targeted POS/T27 acceptance was run after the change, not a full POS or repository regression.
- Group D scoped authorization test passed 1/1 on `inventory-auth-read-matrix-20261213` after the same migrations/seed (TRX run `6baeed67-94a9-459c-b3d2-1da12cfa4ce8`): branch actor reads balance/summary/history/warehouse list within scope; out-of-scope history, product valuation without cost permission, and cross-entity balance read are forbidden. Exact test-file blob: `5937a7a783aea76860e540eb7c4a04f22365db3e`. TRX: `backend/Tests/Integration/TestResults/inventory-44-auth-read-matrix-20261213.trx`. The rest of the matrix remains open.
- Group C adjustment queue/replay acceptance passed within the final 2/2 campaign `inventory-final-g-concurrency-20261213` (TRX run `322b2ff5-0151-4c03-948f-ccfcd94bfe02`). It exposed and corrected adjustment-request idempotency: exact replay returns the persisted request and changed payload is rejected; PostgreSQL assertions verify pending/approved/posted states, cutoff failure without effects, and no new operation/movement/outbox on exact post replay. Adjustment UI refresh and audit-record inspection remain open. Tested blobs: `InventoryRepository.cs` `a496871562954709e296e200838c35debaf9540e`; `InventoryPostgresIntegrationTests.cs` `2f7ee991936ba50177deb2b31834bdc666b2f312`.
- Group G/T48 concurrency acceptance passed 1/1 in `inventory-final-g-concurrency-20261213` (TRX run `322b2ff5-0151-4c03-948f-ccfcd94bfe02`): six issues overlapped twelve balance/summary/history reads, the final quantity reconciled to 14 from 20 less six, and repeat reads added no operation/movement/outbox effects. Test blob: `2f7ee991936ba50177deb2b31834bdc666b2f312`. POS/receipt contention and latency/lock evidence remain open.
- Group H/T43 bounded acceptance passed: ArchitectureTests 23/23 (`8cbf6cf1-1cff-4c3c-9e14-41189f76b802`), disposable OpenAPI contract 1/1 (`544e2705-5e85-41d4-9ecb-8bc1cbb9af0e`), and the fresh-tenant module-lifecycle API case 1/1 (`2f3b8f4f-de92-49ad-97cd-0f062f9f7514`), proving ReadOnly, Disabled and unentitled mutation denials.
- Current ledger: **68 PASS / 42 PARTIAL** among the 110 engineering rows. INV-08 and T43 are closed for their bounded oracles. INV-18 remains PARTIAL because its independent legacy-origin classification assertion is not covered by this POS fixture. Remaining PARTIAL rows are INV-01, 02, 04, 05, 06, 07, 09, 10, 11, 14, 17, 18, 20, 21, 24, 25, 26, 27, 28; T25, 26, 28, 36, 37, 38, 44, 48; IN02, 04, 05, 08, 09, 12, 13, 17, 18, 28, 30, 31, 32, 33, 34. Group D gained read-scope evidence but remains open; Group C gained adjustment queue/replay API evidence but remains open. Groups A and F have no new closures; Group G evidence is bounded but incomplete. Group H T43 is closed for the supported lifecycle/authorization oracle. Group B's other source/cancellation/date assertions remain open. Remaining distinct gaps are detailed in each ledger row. IN29, capacity deferrals, and human IN35 remain separate.
- Status remains **NOT_COMPLETE**. No module completion or production certification claim.

## Historical final acceptance reconciliation — 2026-12-13 (superseded)

This block supersedes prior opening status where it conflicts. Starting tested
source `c774051b2234ca4f6afdaa205c484c1222f011e3` matched `origin/dev`; no
production source changed in this acceptance.

- Inventory Release build: PASS, 0 warnings/errors. IntegrationTests Release
  build: PASS, 0 warnings/errors.
- Disposable PostgreSQL acceptance `inventory-final-accept-20261213` applied
  339 ordered scripts / 29 manifests plus Development Seed. Selected Inventory
  PostgreSQL tests: **16/16 PASS** (`backend/Tests/Modules/Inventory/TestResults/inventory-final-acceptance-inventory-20261213.trx`).
- The first four-test authorization batch after those mutating Inventory
  cases was **2/4** because transfer/count fixture seed balances were consumed
  by execution order. The two failed assertions were the expected shipment
  response (`OK`, actual `BadRequest`) and expected count position lookup.
  Focused clean-seed authorization rerun `inventory-auth-clean-20261213`: **4/4
  PASS**, including transfer source/destination revocation, branch read scope,
  valuation permission/cost redaction and count-post reauthorization
  (`backend/Tests/Integration/TestResults/inventory-final-acceptance-authorization-clean-20261213.trx`).
  Failed mixed-seed evidence remains diagnostic and is not counted as PASS.
- Both exact acceptance runners completed their cleanup; no owned acceptance
  container or volume remained. No shared database, credential or RLS change.
- The Closure Ledger was reconciled requirement-by-requirement; at that historical point exact remaining
  PARTIAL engineering rows were: INV: INV-01, INV-02, INV-04, INV-05, INV-06, INV-07, INV-08, INV-09, INV-10, INV-11, INV-14, INV-17, INV-18, INV-20, INV-21, INV-24, INV-25, INV-26, INV-27, INV-28; T: T25, T26, T28, T36, T37, T38, T43, T44, T48; IN: IN02, IN04, IN05, IN08, IN09, IN12, IN13, IN17, IN18, IN28, IN30, IN31, IN32, IN33, IN34. IN29 remains separately approved and
  non-blocking; million-scale/extended capacity are explicitly deferred; IN35
  is separate human operational approval. Engineering disposition remains
  **NOT_COMPLETE**; this is not MODULE COMPLETE or production certification.
- Previously accepted T29/T31/T34, Ledger rollback/RLS, D13/D14, Sales and
  Collections, broker recovery, and 12/12 interaction matrix were reused at
  their recorded source/run identities and not rerun.

## Final engineering closure — current, 2026-12-13

### Reconciled owner, Ledger and security acceptance — current continuation

This update supersedes the immediately following older bounded-owner subsection
where its T29/T31/T34 or Ledger/RLS dispositions differ. The worktree began at
`4e408d24645bb21dba81b5c72b3cee29c3ea6fa3`, equal to `origin/dev`.

- Pre-runtime review reconciled the 112 individual Closure Ledger rows against
  existing runs, removing repeated T45 transfer evidence and retaining exact
  row-level limits. T29/T34 ran on disposable runtime
  `inventory-close-rem-20261213` (339 scripts/29 manifests + Development Seed);
  T31/Ledger ran on separate `inventory-close-final2-20261213` with the same
  migration/seed set. Final IntegrationTests and LedgerTests Release builds
  passed with 0 warnings/errors.
- On fresh runtime `inventory-close-rem-20261213`, T29 passed 1/1
  (`inventory-close-t29-20261213.trx`): partial receipt,
  commercial SupplierCredit, independently approved Quality physical return,
  source/quantity reconciliation, replay and exact balanced journal assertions.
  T34 passed 1/1 (`inventory-close-t34-20261213.trx`): independent EA/KG
  population results and fail-closed foreign-currency receipt with no persisted
  side effects. The T29 and T34 cases shared their migration/seed initialization;
  these paths were unchanged by the later Service-only production correction.
  The final IntegrationTests Release build includes that correction.
- On `inventory-close-final2-20261213`, Service T31 passed 1/1 after one
  test-expectation correction
  (`inventory-close-t31-service-final-retry-20261213.trx`). Assertions cover
  owner/source identity, UOM and conversion snapshot, entered/base quantity,
  valued issue and return, and exact replay without duplicate Inventory
  operation/valuation. The separate existing Manufacturing T30 evidence covers
  material/output/return and completion replay; this matches T31's independent
  owner-workflow wording.
- Ledger rollback and security passed 11/11 in the same runtime
  (`backend/Tests/Modules/Ledger/TestResults/inventory-close-ledger-rollback-rls-final-20261213.trx`): injected posting failures roll back accounting fact,
  journal, audit/outbox and source state; runtime role has no RLS bypass, RLS
  is forced, and tenant/entity isolation is verified. Existing broker,
  projection rebuild, opening retry and transfer recovery evidence is reused.
- Historical valuation restatement is not an applicable recovery capability
  under the frozen correction policy. Supported rebuild reconstructs projections
  from immutable movement facts; D14 is the approved current-state correction.
- The first T31 retest failed only because the assertion expected the full
  two-unit issue value for a one-unit return. The independent expected amount
  was corrected to one unit's frozen issue cost; final T31 then passed 1/1.
  No test was weakened.
- Remaining scope is tracked by distinct open Closure Ledger rows, including
  non-capacity workload/recovery cases. Million-scale and extended capacity
  certification remain Product Owner-deferred, not passed. IN35 remains human
  operational acceptance. Overall status: **NOT_COMPLETE**.

### Latest bounded owner-integration and valuation-display verification

This subsection supersedes earlier 2026-12-13 opening status where it conflicts.
Status remains **NOT_COMPLETE**. The checkout started at
`14261f40968516b829f5f94d2ac11588236c91c3`, equal to `origin/dev`.

- One fresh disposable PostgreSQL runtime,
  `inventory-final-rem-service-ui-verified-20261213`, applied 339 ordered
  scripts across 29 manifests and Development Seed. The Release IntegrationTests
  build passed with 0 warnings/errors. Focused sequential PostgreSQL results:
  POS lot/serial return **1/1**; T27 partial fulfillment/physical return
  **1/1**; T29 supplier credit **1/1**; T30 valued Manufacturing return/output
  **1/1**; QA12/QA14 supplier return controls **2/2**; Service owner outcomes
  **1/1**. The runtime callback completed and removed its owned container and
  bind storage.
- T27's fixture now verifies persisted partial Sales fulfillment and physical
  return effects. T29 verifies split PO receipt, exact supplier credit and
  journal values, return lineage/replay, plus separately exercised Quality
  restriction/failure behavior. T29 remains **PARTIAL** because one combined
  multi-line physical return + SupplierCredit + Quality disposition oracle is
  not covered.
- T30 derives Manufacturing return cost/currency from persisted Inventory
  issue valuation facts. Its assertions cover return value and lineage,
  Inventory quantity, WIP/output allocation, nonempty accounting facts and
  journal entries, account roles and exact amounts, and Inventory control
  reconciliation. Ledger posts the Manufacturing return counterpart to COGS.
  This closes only the tested bounded return/output fixture.
- `RealServiceOutcomesReconcileAcrossOwnedModules` passed **1/1** with the
  runtime database environment. T31 remains **PARTIAL** pending a complete
  combined source/UOM/replay/no-duplicate Manufacturing and Service parts
  oracle. T34 remains **PARTIAL** pending a direct mixed-currency and
  mixed-UOM report fixture.
- Inventory valuation reconciliation now reports loading, unavailable, error,
  matched and actual discrepancy separately; absent data no longer appears as
  a financial discrepancy. Focused real-stack Playwright passed **1/1**.
  Frontend typecheck passed; frontend architecture, fixture and localization
  gates passed; focused Inventory slice tests passed **13/13**. Integration
  Release build passed with 0 warnings/errors.
- Previously accepted Sales 2,200 EGP, Collections 622,815/30,550/592,265 EGP,
  the 12/12 UI interaction matrix, bounded workloads, D13/D14, Inventory and
  Worker evidence remain at their recorded run identities and were not
  needlessly repeated. Million-scale and extended capacity certification stay
  explicitly Product Owner-deferred; IN35 remains human operational approval.
- Remaining engineering work is not represented as complete: integrated T29
  Quality return, T31/T34 gaps, other open individual INV/T/IN rows, the
  outstanding IN33 non-capacity oracles and IN34 incident drills remain.
  Overall status: **NOT_COMPLETE**.

### Earlier D13/D14 campaign snapshot — preserved historical evidence

The following campaign records its exact historical run identities; it is
superseded by the latest bounded verification subsection above wherever the
current source or dispositions differ.

Status remains **NOT_COMPLETE**. The previously measured UI interaction matrix
is retained at **12/12**; the 500-line measurements, 1,000-position count, and
concurrency evidence remain bounded evidence at their recorded run identities.
The current checkout began at `ecc9e86fc7300fcbcffc8f5eabba44f3d38b4938`,
which matched `origin/dev` before these changes.

- Independent D13/D14 corrections: fresh disposable PostgreSQL TestId
  `inventory-d14-t30-final2-20261213` applied 339 ordered scripts across 29
  module manifests and Development Seed; T30 passed **1/1** in Release
  (`backend/Tests/Integration/TestResults/inventory-d14-t30-final2.trx`). The
  test independently checks 25 EGP allocated to each of two orders under the
  same policy, keeps later outputs on the order's frozen policy version, rejects
  a current-state correction dated before an already-posted correction, proves
  stale pending source corrections do not block receipt reversal, and requires
  an independently posted equal/opposite correction before reversing a posted
  source correction. Expected quantity/value and original movement counts are
  read independently from PostgreSQL. The owned disposable container and
  temporary storage were absent after completion.
- T33 and the Manufacturing D13 policy PostgreSQL oracle passed **2/2** in
  `inventory-d13-d14-final3-20261213` after 339 scripts and Development Seed.
  That test run included a failing T30 fixture attempt; the T30 fixture was
  corrected afterward and its final result is the separate 1/1 run above. The
  D13/T33 passes remain valid because their source paths and assertions were
  unchanged by that fixture-only adjustment.
- D13 now pins the first approved allocation policy/version used by each
  production order and scopes allocated amount/quantity totals to that order.
  D14 rejects posting current-state valuation corrections before the latest
  valuation date and distinguishes pending/stale correction plans from posted
  source corrections during receipt reversal. Posted changes are compensated
  through a new approved correction; original movements and journals remain
  immutable.
- The D14 review/create/approve/history workflow is exposed in the existing
  Inventory valuation workspace; D13 policy discovery/configuration/approval
  is exposed in the existing Manufacturing costing workspace. A fresh local
  real-stack browser campaign `inventory-d13-d14-ui-final-20261213` passed
  **2/2** using one disposable PostgreSQL runtime, 339 ordered scripts, 29
  manifests, Development Seed, API, Worker, Vite and one browser worker. D13
  created a policy in the UI and a distinct authorized actor approved it; the
  persisted policy has one rule and different creator/approver identities.
  D14 created a +1.25 EGP correction after a seeded +20 EGP receipt, then a
  distinct actor approved and posted it. Independent PostgreSQL checks found
  carrying value 21.25 EGP, unchanged physical quantity, one posted correction
  fact, one journal, and two balanced 1.25 EGP journal lines. The UI displayed
  the actual product name and SKU. Screenshots were opened and inspected:
  `artifacts/test-results/inventory-d13-d14-ui-final-20261213/screenshots/`.
  The final affected Playwright tests, TypeScript typecheck, and API/DbMigrator
  Debug builds passed after the last source change; broader frontend 327/327
  remains prior evidence, not rerun in this focused closure.
- Initial focused T30 runs exposed only acceptance-fixture mistakes (order
  closed before co-product reporting, source correction attempted against a
  Moving Average product, and fixed row-count expectations); these were
  corrected. They are superseded by the final T30 1/1 result and are not
  represented as product failures or passes.
- Confirmed defects corrected in this delivery: D13 effective permission lookup
  read a nonexistent session-context field; D14 administrator seed omitted
  `inventory.revaluation.create` and `.approve`; correction history rendered
  opaque variant IDs instead of resolving Catalog product labels. These were
  verified by the two final real-browser journeys above.
- Product Owner explicitly deferred million-scale workloads and extended
  capacity certification. They are **not passed** and are excluded from this
  expedited engineering disposition. Existing bounded 500-line, 1,000-position,
  concurrency, and 12/12 interaction evidence is retained without a production
  capacity claim. Human IN35 approval remains separate.

### Prior verified evidence snapshot (historical source identity)

- Fresh disposable PostgreSQL TestId `inventory-final-closure-20261213d`
  applied 339 ordered migration scripts from 29 module manifests and the
  Development Seed using separate admin/runtime credentials. Integration
  tests T30/T33/T46 plus D13 policy passed **4/4**; Inventory passed **39/39**;
  Manufacturing **25/25**; Ledger D14 **4/4**. The runner reported successful
  acceptance completion and removed its exact container/bind data. The outer
  PowerShell wrapper returned exit 1 after green test summaries; no test or
  cleanup error was emitted, so that wrapper anomaly is disclosed separately.
- T30/T33 now have current PostgreSQL evidence for partial output allocations,
  WIP and Ledger reconciliation, loss retained in WIP, actual journal facts,
  correction effective date, source lineage, period rejection and reversal.
  D14 also passed the forward-upgrade simulation and Ledger integration
  coverage. This is synthetic policy verification, not a company policy
  approval.
- Release builds for Inventory, Manufacturing, Ledger, DbMigrator,
  IntegrationTests and affected test projects passed with 0 warnings/errors.
  Architecture tests passed **23/23**. OpenAPI contract now documents three
  D14 paths and passes with Inventory at 65 paths; API drift/breaking checks,
  31 module manifests, database policy, 342-file migration policy, frontend
  boundaries/fixtures/localization, and 73 repository release controls pass.
  pnpm emitted a non-failing engine warning because local Node is 24.15.0 and
  package.json requests 24.13.0.
- Optional warehouse policies passed **2/2** focused real-browser acceptance on
  separate disposable migrated/seeded PostgreSQL runtimes (`inventory-final-in26-browser-20261213`,
  `inventory-final-in27-browser-retry-20261213`). Putaway toggling produced/removed
  suggestions without a receipt step. Picking was absent by default, enabled for
  the exact lot/location/quantity, disabled again, and direct issue persisted the
  remaining quantity. The IN27 Arabic screenshot was inspected. TypeScript,
  frontend architecture fixtures and localization passed after the UI changes.
  Both runners exited 0 and cleaned their owned container/data; no Docker volume
  was added. These are bounded policy journeys, not full warehouse authorization
  or mission acceptance.
- D13 is implemented using versioned configurable legal-entity/plant
  allocation rules. D14 supports append-only value-only current-stock
  corrections for FIFO and Moving Average, preserving movement quantity and
  historical journals; consumed source-specific value is exposed as
  unapplied. Company-specific policy and historical recalculation are not
  claimed.
- Final-candidate Ledger regression passed **60/60** including real Worker
  publication after RabbitMQ recovery. Run `inventory-final-ledger-rabbit-20261213`
  applied 339 ordered scripts/29 manifests plus Development Seed. TRX:
  `backend/Tests/Modules/Ledger/TestResults/inventory-final-ledger-full-verified.trx`.
  The temporary broker used authenticated test credentials and ephemeral
  `tmpfs`; container cleanup passed.
- Analysis passed **46/46** on `inventory-final-analysis-20261213`, including
  PostgreSQL integration tests and the Sales analyzer's exact **2,200 EGP**
  assertion. Collections real-stack browser/API passed **1/1** on
  `inventory-final-collections-e2e-20261213` using Development Seed,
  PostgreSQL, API, AnalysisWorker and Vite. The six exact metrics were
  **622,815 / 622,815 / 622,815 / 30,550 / 592,265 / 592,265 EGP**. The
  populated result showed **35 recommendations** and **39 evidence items**.
  Fresh Arabic, English and 390px Arabic screenshots were inspected at
  `artifacts/analysis-acceptance/product-ux-20261208/collections/`.
- Current focused QA-27 run passed **2/2** on fresh seeded disposable
  PostgreSQL `inventory-final-qa27-20261213`: expired-lot issue remained blocked,
  approved Quality scrap removed exactly 2 units once, replay returned the same
  owner operation, and the restriction was released. TRX:
  `backend/Tests/Integration/TestResults/inventory-final-qa27-20261213.trx`.
  T13's expired-scrap acceptance is now PASS; full IN13 lot mutation/lineage
  reconciliation remains open.
- IN34 projection-mismatch recovery passed **1/1** on fresh migrated/seeded
  PostgreSQL `inventory-final-in34-projection-20261213` (339 scripts / 29
  manifests). The rebuild test repaired stale and missing balances, preserved
  reservations, rejected an unsafe run and confirmed idempotent replay. TRX:
  `backend/Tests/Integration/TestResults/inventory-in34-projection-20261213.trx`.
  This is one recovery scenario, not completion of the IN34 incident matrix.
- T29 integrated supplier-return financial acceptance passed **1/1** on fresh
  seeded PostgreSQL `inventory-final-t29-return-20261213` (339 scripts/29
  manifests). Partial PO receipts, exact invoice/credit-note adjustment,
  balanced nonempty VendorCreditNote journal, return lineage and replay were
  asserted. TRX:
  `backend/Tests/Integration/TestResults/inventory-final-t29-return-20261213.trx`.
  The combined multi-line physical return plus Quality disposition remains open.
- T11 damaged-transfer receipt is now **PASS (bounded)**. Focused PostgreSQL
  `InstantAndInTransitTransfersConserveStockAndAreReplaySafe` passed **1/1** on
  `inventory-final-t11-damage-20261213`: damaged quantity entered destination
  as unavailable, missing quantity remained in transit, good quantity was later
  received, totals conserved, over-receipt had no effects, and a changed-status
  replay conflicted. Real browser multi-line transfer flow passed **1/1** on
  `inventory-final-t11-browser-copy-20261213`, asserting the Arabic damage
  control is keyboard operable and persisted Available/Damaged/InTransit
  balances. Screenshots inspected:
  `artifacts/inventory-implementation-20261208/screenshots/21-transfer-damaged-receipt-ar.png` and
  `artifacts/inventory-implementation-20261208/screenshots/12-transfer-multi-line-partial-ar.png`.
  Additional Quality disposition lifecycle remains outside this exact oracle.
- D14 value-correction API acceptance passed **1/1** on fresh seeded PostgreSQL
  `inventory-final-d14-api-20261213` (339 scripts/29 manifests). Scoped create,
  independent approval, self-approval denial, unauthorized create denial,
  replay, changed-payload conflict, stable stock quantity and exactly one
  Ledger fact were asserted. TRX:
  `backend/Tests/Integration/TestResults/inventory-final-d14-api-20261213.trx`.
  The strengthened final run `inventory-final-d14-value-reconcile-20261213`
  passed **1/1** after independent carrying-value assertions were added: the
  valued receipt increased Inventory carrying value by exactly 20 EGP and the
  approved value correction increased it by exactly 1 EGP (total +21), alongside
  the single posted Ledger fact and unchanged quantity. TRX:
  `backend/Tests/Integration/TestResults/inventory-final-d14-valuation-reconcile-20261213.trx`.
  A follow-up real API run `inventory-final-d14-read-auth-retry-20261213`
  passed **1/1** after the test assertion was corrected to the canonical
  `requestedSignedValueDelta` response field. It proves creator-only and
  unprivileged list/detail requests are denied while the independent approver
  can read the pending correction. TRX:
  `backend/Tests/Integration/TestResults/inventory-final-d14-read-auth-retry-20261213.trx`.
  This does not close export disclosure or the broader valuation/cost permission
  matrix. The exact source-value delta is proven; full balance-to-Ledger incident
  reconciliation remains open.
- The current Inventory authorization API class passed **5/5** on fresh
  migrated/seeded PostgreSQL `inventory-final-auth-class-20261213` (339
  scripts/29 manifests). It covered branch-scoped reads, valued-receipt cost
  permissions/redaction, D14 correction creation and independent approval,
  transfer source/destination revocation and recovery, and count-posting
  permission revalidation. TRX:
  `backend/Tests/Integration/TestResults/inventory-final-auth-class-20261213.trx`.
  Remaining browser, list/detail/export disclosure and multi-entity security
  matrices remain separate.
- Mandatory closure remains open: additional row-specific owner and
  authorization/recovery acceptance, full IN33 population/concurrency/latency
  work, remaining IN34 incident drills, and final individual ledger SHA
  binding. T42 Sales/Collections financial regression was executed above.
  IN29 is a
  separate governed nonblocking deferral; IN35 is human operational signoff.
  Do not report `READY_FOR_EXPLICIT_OPERATIONAL_ACCEPTANCE` or
  `MODULE COMPLETE` from this bounded campaign.

## Controlled operational delivery — historical snapshot, 2026-12-12

This bounded assignment began at `9475dc910f0ddd814654cd490f878d8baced4506` and remains separate from the suspended open-ended Inventory mission. The transfer dialog supports stable dynamic lines from the existing two-line minimum through the backend's 100-line limit; its real browser create/ship/partial-receipt regression passed 1/1. The automated interaction matrix now has **12/12 measured PASS cases**. The previously interrupted Transfer-1 row was run once in a focused follow-up after associating visible labels with their controls. The broader Inventory mission remains **NOT COMPLETE**. Previously accepted scoped receipt/issue/revocation runtime remains 3/3. D13/D14, remaining IN33/IN34 work, and human IN35 remain unresolved.

### Automated interaction measurements — current evidence, 2026-12-12

- Receipt-1 and receipt-20 remain from disposable runtime `inventory-measurement-final-20261212`; the other 10 matrix cases and the multi-line transfer regression remain from `inventory-measurement-continuation-20261212`. The missing Transfer-1 case passed in focused disposable runtime `inventory-transfer-one-20261212`, with **337/337** ordered migrations, Development Seed, one API/Vite/AnalysisWorker stack and one Chromium worker. No previously successful matrix case was rerun.
- Transfer-1 command: `pnpm exec playwright test tests/e2e/inventory-real-stack.spec.ts --grep 'measures the real UI interaction matrix' --workers=1 --reporter=line --trace on`. Explicit page/action/response limits were 15s/8s/20s; the case timeout was 120s. Step-level diagnostics show the source/destination controls were found by their accessible names and every workflow step passed.
- Transfer-1 measured **1/1 line**, **8 interactions**, **0 repeated shared-field entries**, **1 instant-transfer confirmation**, **4,629 ms** browser elapsed, **361 ms** creation response and **263 ms** shipment response. Persisted transfer `01a26b89-6b9f-7227-b224-a455668322dd` is `Received`; requested/shipped/received quantities are all **1**. Independently queried on-hand quantities changed from source **10 to 9** and destination **0 to 1**. The run is in `artifacts/test-results/inventory-transfer-one-20261212/`; it includes the sanitized matrix JSON, Playwright log/trace, API/Vite/Worker stdout/stderr and process exit record. All three services were ready before the browser run. The runner removed its exact container and bind storage; no shared database or Docker volume was touched.
- The earlier seven-minute Transfer-1 interruption is retained as historical evidence only and is superseded by the focused PASS above. Its old command lacked explicit timeouts and did not use the accessible warehouse names; the current run used the named controls. The earlier Vite exit/recovery for Receipt-100 remains historical and unchanged; Receipt-100 had already passed after the Vite-only retry.
- Process output and exit events are in `artifacts/test-results/inventory-measurement-continuation-20261212/` (`services-*/` and `service-processes.json`). Per-case sanitized results are in its `measurement-cases/`; the retained receipt-1/20 records are in `artifacts/test-results/inventory-measurement-final-20261212/measurement-cases/`.
- Historical continuation process record: API PID 5596 and AnalysisWorker PID 6352 stayed ready until harness cleanup, then were stopped with exit -1; initial Vite PID 2264 exited naturally with -1073740791, replacement Vite PID 3788 stayed ready and was stopped by harness with exit -1. The old run's API/Vite/Worker stderr files were empty; stdout files remain retained. Its Transfer-1 attempt returned exit 1 after its owned worker was stopped, and that continuation callback was incomplete at that time. This historical failure is superseded by the focused Transfer-1 PASS documented above. The new run's service output and exit record are in its own run directory.

| Scenario | Requested / actual lines | Result | UI interactions | Repeated shared fields | Physical confirmation | Browser elapsed | API response duration | Persisted result / limitation |
|---|---:|---|---:|---:|---:|---:|---|---|
| Receipt 1 | 1 / 1 | PASS | 6 | 0 | 1 receipt | 3,778 ms | 482 ms | 1 movement; +1 base quantity. |
| Receipt 20 | 20 / 20 | PASS | 82 | 0 | 1 receipt | 24,152 ms | 1,139 ms | 20 movements; +20 base quantity. |
| Receipt 100 | 100 / 100 | PASS after Vite-only recovery | 402 | 0 | 1 receipt | 275,315 ms | 3,823 ms | 100 movements; +100 base quantity. First attempt failed after Vite exit `-1073740791`; retry passed. |
| Issue 1 | 1 / 1 | PASS | 6 | 0 | 1 issue | 3,685 ms | 463 ms | 1 movement; −1 base quantity. |
| Issue 20 | 20 / 20 | PASS | 82 | 0 | 1 issue | 24,690 ms | 975 ms | 20 movements; −20 base quantity. |
| Issue 100 | 100 / 100 | PASS | 402 | 0 | 1 issue | 290,920 ms | 3,902 ms | 100 movements; −100 base quantity. |
| Transfer 1 | 1 / 1 | PASS | 8 | 0 | 1 instant transfer | 4,629 ms | Create 361 ms; ship 263 ms | Persisted `Received`; requested/shipped/received 1; source 10→9, destination 0→1. Earlier interruption is superseded history. |
| Transfer 20 | 20 / 20 | PASS | 102 | 0 | 1 shipment | 23,193 ms | Create 674 ms; ship 1,866 ms | 20 lines shipped; status `Shipped`; 20 shipped, 0 received. Destination receipt is separate. |
| Transfer 100 | 100 / 100 | PASS | 502 | 0 | 1 shipment | 272,082 ms | Create 2,195 ms; ship 8,395 ms | 100 lines shipped; status `Shipped`; 100 shipped, 0 received. Destination receipt is separate. |
| Count 1 | 1 / 1 | PASS — entries saved | 6 | 0 | 0 final postings | 2,084 ms | 266 ms | 1/1 position durably counted; total 1; 1 intermediate save; not posted. |
| Count 20 | 20 / 20 | PASS — entries saved | 25 | 0 | 0 final postings | 3,476 ms | 305 ms | 20/20 positions durably counted; total 20; 1 intermediate save; not posted. |
| Count 100 | 100 / 100 | PASS — entries saved | 107 | 0 | 0 final postings | 13,382 ms | 485 ms + 692 ms | 100/100 positions durably counted; total 100; 2 intermediate saves; not posted. |

- Counts are automated UI actions and elapsed browser time, not employee handling time. Fixture setup was outside the UI timer where prepared before the journey. Count measurements cover durable entry saves and do not claim approval or final physical-count posting. Transfer-20/100 cover shipment only; inventory remained in transit and destination receipt was excluded. Transfer-1 is the existing instant workflow and its single confirmation records the persisted `Received` state; it is not a separate dispatch/receipt user journey.
- Persisted movement quantities were queried by source document identity. The non-valuated seed product generated zero valuation entries; this is not a valuation acceptance assertion. Transfer documents were read after commit and checked for line count, shipped quantities, custody status, and zero received quantity.
- `pnpm run typecheck` passed after the transfer label/test changes. The affected multi-line transfer regression remains **1/1** from the earlier continuation run; the Transfer-1 focused browser acceptance is **1/1** from `inventory-transfer-one-20261212`. Its Playwright trace is `frontend/test-results/inventory-real-stack-Inven-9866e-transfer-and-physical-count-chromium/trace.zip`. Process logs and status are in the run evidence directory above. Human handling time is separate; Docker's disposable-runner cleanup completed and the host's existing shared volumes were not modified.
### Final scoped runtime acceptance — 2026-12-12

- Source/test commit: `faac456f460ddb77cc4f943ecc00d32d1541e9b5`.
- One consolidated disposable local run, TestId
  `inventory-final-runtime-cc6804`, applied/verified **337 ordered migrations**
  and Development Seed, then passed **3/3** Playwright scenarios with one
  Chromium worker. Command: `pnpm exec playwright test
  tests/e2e/inventory-real-stack.spec.ts --grep 'records a one-line receipt|receives
  and issues lot-|denies browser transfer receipt' --workers=1 --reporter=line`.
  `frontend/test-results/.last-run.json` reports `passed` with zero failed tests.
- Lot and serial acceptance: receipt recorded traceability identity and source
  lineage, then issue consumed the received lot/serial; persisted serial state
  advanced to `OnHand` and then `Issued`. Receipt/issue history included the
  corresponding source document and tracking identity.
- Lost-response recovery: receipt and issue committed while the browser-facing
  responses were intentionally dropped. After dialog closure and page reload,
  the UI replayed the identical document/payload and received the original
  result. Before/after PostgreSQL snapshots proved exact no-duplicate stock,
  valuation, and Ledger effects. Receipt remained `2 movements | 1 valuation |
  qty +3 | value +15 EGP | 1 accounting fact | 1 journal | 2 journal lines`;
  issue remained `2 movements | 1 valuation | qty -1 | value -5 EGP | 1
  accounting fact | 1 journal | 2 journal lines`. Issue recovery succeeded
  even though the original issue had already consumed availability.
- Transfer authorization: the browser shipped a two-line transfer, then the
  destination receipt permission was revoked. The attempted receipt returned
  HTTP **403**, both lines remained in `Shipped` custody with zero received
  quantity, and regrant allowed an authorized partial receipt (HTTP **200**).
- Fresh screenshots were visually opened and inspected:
  `artifacts/test-results/inventory-final-runtime-cc6804/screenshots/16-receipt-one-line-confirmed-ar.png`,
  `17-receipt-multi-line-replayed-ar.png`,
  `18-issue-multi-line-confirmed-ar.png`, and
  `21-transfer-permission-revocation-recovered-ar.png`.
- The disposable runner removed its container and owned temporary data
  directory. No acceptance container remained; Docker volume count stayed at
  **71**. No shared Development database, credential, RLS policy, or volume was
  touched. API/Vite/worker test processes left no project listeners on ports
  5080, 5092, or 5173.
- Automated interactions measured in the final run: one-line receipt **6 actions
  / 1 confirmation / 1,642 ms browser elapsed**; two-line receipt **12 actions /
  1 physical confirmation / 1 replay / 6,484 ms**; two-line issue **10 actions
  / 1 confirmation / 14,438 ms**. Browser elapsed includes automation, catalog/API
  waits and is not employee handling time. The requested 1/20/100 matrix for
  receipt, issue, transfer and count was not completed; existing transfer UI
  covers a two-line document and current count evidence is not a measured size
  matrix. No unsupported line-count capability or human-time result is claimed.

This runtime closes the previously open browser transfer-permission-revocation
scenario and the targeted lot/serial plus receipt/issue replay scenarios. WP-C
remains **PARTIAL** solely for the requested 1/20/100 automated interaction
matrix where supported and separate human handling-time acceptance. The broader
suspended Inventory mission, D13/D14, IN29, full IN33/IN34, and human IN35 are
unchanged and out of this bounded runtime assignment.

- Fresh disposable local PostgreSQL runtime `acceptance_inv_bounded_wp_1212`
  applied/verified **337 ordered migrations** and the canonical Development
  Seed with separate admin/runtime connections. Inventory PostgreSQL passed
  **35/35** (`backend/Tests/Modules/Inventory/TestResults/inventory-wp-current.trx`);
  the focused API/authorization/Quality group passed **5/5**
  (`backend/Tests/Integration/TestResults/inventory-wp-auth-current.trx`).
- WP-A: the exact 100-unit fixture reports 100 physical, 20 reserved, 15
  QualityHold, 5 Damaged, and **60 eligible free**; physical balances remain
  intact. The same current integration batch proves branch warehouse read
  isolation, separately gated cost visibility, source/destination transfer
  authorization with revocation, count posting permission recheck, and QA-27
  expired-lot issue denial plus one approved scrap with exact replay and no
  duplicate effects.
- WP-B: atomic receipt and issue documents support 1–500 lines with shared
  header dates/warehouse, stable document/line identities, one transaction,
  exact replay and changed-payload conflict. API/PostgreSQL tests cover atomic
  invalid-line rejection. Real browser run
  `acceptance_inv_bounded_ops_final3_1212` applied/verified 337 scripts and
  seed, then passed the one-line and multi-line receipt lost-response replay
  journey plus two-line issue and post-reload quantity assertions (**1/1**).
  It recorded 6 browser actions for one receipt, 12 for a two-line receipt,
  and 10 for a two-line issue; elapsed browser times include catalog/API waits,
  so they are not employee handling-time measurements. Screenshots 17 and 18
  were freshly captured and visually inspected. The receipt replay screen has
  no technical operation ID; issue success is accurately described as two
  issue lines. A separate real-stack browser run on
  `acceptance_inv_opening_line_correction_final_1212` passed **1/1** after 337
  scripts and Development Seed: the API persisted a deliberately invalid
  product reference while its create response was dropped; reload recovered
  the user's selected product and marked the row invalid; the user corrected
  the row in the UI, posting returned HTTP 200, and a further reload confirmed
  `Posted`, one posted line, and exactly +2 physical units. The recovered
  product name remains visible after correction and posting. Screenshot
  `artifacts/inventory-implementation-20261208/screenshots/19-opening-batch-recovered-posted-ar.png`
  was freshly opened and inspected after the correction journey.
- Server paging: disposable runtime
  `acceptance_inv_stock_ui_page2_1212` applied 337 ordered migrations and the
  Development Seed. The real browser created 101 eligible stock positions in
  separate locations, verified API pages of 100 and 1 plus `positionCount=101`,
  searched the product in the Stock tab, rendered 100 data rows on page 1,
  then navigated to page 2 and rendered the final row (**1/1**, 30.8 seconds).
  Screenshot `artifacts/inventory-implementation-20261208/screenshots/20-stock-position-page-two-ar.png`
  was opened and inspected; it shows page 2 active and the single persisted
  position. Initial attempts exposed a test-only non-Guid line identity and a
  stale total-label locator; both were corrected before the passing run.
- The full earlier current E2E batch had 13 passing scenarios and two stale
  stock-page selectors; the selectors were corrected and passed **2/2** in a
  targeted real-stack rerun. The new multi-line receipt/issue journey passed
  **1/1** after its textbox and localized-message assertions were corrected.
  Report these as current individual acceptance passes across runs, not as a
  single 16/16 Playwright invocation.
- `IntegrationTests.csproj` Release build passed with 0 warnings/errors;
  frontend production build passed (Vite reports existing large-chunk
  warnings). Root/frontend typecheck passed; frontend tests passed **327/327**;
  Inventory slice tests passed **12/12**; frontend architecture/localization,
  all 31 module manifests, 340 SQL migration-policy files, and generated API
  drift for 64 paths passed. Node 24.15.0 differs from the declared 24.13.0
  engine; commands completed successfully.
- Final consolidated local gates were rerun on code/test/API source
  `bfbd9311811b412edaffe4775371f30b4fc8ba1a`: root+frontend typecheck;
  frontend **327/327**; frontend boundaries/fixtures/localization; **31** module
  manifests; database policy; **340** migration-policy SQL files; OpenAPI
  contract across nine documents including **61 Inventory paths**; generated
  API drift **64/64**; repository release gates **73/73**; Vite Release build;
  and IntegrationTests Release build with **0 warnings / 0 errors**. The first
  consolidated contract check exposed the two newly implemented batch routes
  missing from Inventory OpenAPI. Their bounded request/result schemas were
  added, then contract and drift checks passed. The Vite large-chunk advisory
  and Node engine mismatch (24.15.0 installed vs 24.13.0 specified) remain
  non-failing environment/build notices.
- Disposable acceptance cleanup left no containers and Docker volume count
  remained **71**. No shared development database, credentials, or RLS policy
  was changed. After server-paging acceptance, the test-ID container was absent,
  its temporary bind directory was absent, and Docker volume count remained 71.

WP-C remains **PARTIAL** only for the uncompleted 1/20/100 automated UI
interaction matrix across receipt, issue, transfer, and count. Browser transfer
permission revocation is now proven in the final scoped run. Recorded browser
action counts are automated interaction counts, not elapsed employee time; the
timings include automation, catalog, and API waits. Actual human handling time
was not measured.
Existing multi-line transfer, optional putaway, inline/scoped/blind count,
scan ambiguity/replay, and transfer refresh/retry evidence is retained. The
fresh Inventory PostgreSQL suite **35/35** includes the exact availability
vector (100 physical = 60 eligible free + 20 reserved + 15 QualityHold + 5
Damaged), the factor-12 carton conversion through receipt/issue/return, and
warehouse-scoped authorization/revocation. The focused real API authorization
group passed **5/5**. The browser revocation gap is closed by the final scoped
runtime acceptance above.

The opening-batch browser run logged a repeated React duplicate-key warning
for UUID `aad8a34b-344c-9e5b-8d58-57f182fc6528`. It did not affect the
asserted persisted recovery, correction, posting, or stock results. Per the
bounded scope it was recorded once and not investigated absent a demonstrated
business, integrity, or security effect.

WP-D affected gates are recorded above; no broad module or production
acceptance is claimed. D13/D14 remain governed financial decisions; IN29 is a
non-blocking deferral; full IN33, remaining IN34, and human IN35 retain their
own statuses. No `MODULE COMPLETE` or production certification is claimed.
The exact tested code SHA is recorded in the manifest/checkpoint. The delivery
documentation/checksum commit follows the tested code commit without changing
application behavior.

## Historical runtime and repeated-workload snapshot — 2026-12-12

- A second single-database batch applied/verified 335 ordered migrations and
  Development Seed, then passed Manufacturing P0 **2/2** and IN34 projection
  rebuild **1/1**. TRXs:
  `backend/Tests/Integration/TestResults/inventory-mfg-p0-20261212.trx` and
  `backend/Tests/Integration/TestResults/inventory-in34-rebuild-20261212.trx`.
  IN34 exercised stale/missing projection repair, reservation conservation,
  fail-closed invalid reservation handling and repeat idempotence. Cleanup left
  no containers and the volume count remained 71.
- After commit `0aebdffc3ad0824d1671c3c753904ee5b069f59b`, one bounded
  disposable PostgreSQL batch applied and verified **335/335** ordered scripts,
  ran the canonical two-tenant Development Seed, then passed Inventory
  PostgreSQL **19/19** and transfer authorization **3/3**. TRXs:
  `backend/Tests/Modules/Inventory/TestResults/inventory-stabilize-postgres-20261212.trx`
  and `backend/Tests/Integration/TestResults/inventory-stabilize-auth-20261212.trx`.
  The two optional `ManufacturingP0PostgresAcceptanceTests` cases were
  **SKIPPED**, not passed, because this runner does not supply
  `TODIR_MFG_P0_TEST_CONNECTION` and `TODIR_MFG_P0_TENANT_ID`; prior T30/T33
  evidence remains separately recorded. No production source changed in this
  batch.
- The bounded batch cleanup removed its container and owned bind storage; no
  anonymous Docker volume was created and the Docker volume count remained 71.
- The Docker Engine responds (`29.2.1`) and WSL's `docker-desktop` distro is
  running, but `docker ps -a` has no containers. The canonical Compose PostgreSQL
  endpoint `127.0.0.1:15432` refuses TCP. No Compose administrator credential
  is present in Process, User, or Machine environment variables, so the existing
  development service cannot be restored from the authorized local config.
- Native PostgreSQL services 17 and 18 are running, and `127.0.0.1:5432` accepts
  connections, but a read-only login using the configured `erp_app` credentials
  fails with `FATAL: password authentication failed for user "erp_app"`.
  No credentials were reset and no databases, volumes, or RLS settings were
  changed. This is the precise current runtime blocker for ordinary Development
  database acceptance.
- `disposable-postgres-acceptance.ps1` already supports the canonical existing
  Development database through `-UseExistingDevelopment`; source inspection
  found no fixed free-space threshold in that runner. No threshold change was
  necessary.
- T46/IN33 was run three sequential times on one migrated/seeded disposable
  PostgreSQL database. 1/20/100/500-line transaction medians were
  **666.6/1,430.9/5,716.4/25,981.9 ms**; 500-line range was
  **24,968.8–26,552.5 ms**. Each run recorded **49/676/3,316/16,516** DB
  commands and **8/8** hot-product commits. These are backend workload
  measurements, not browser effort or production capacity evidence.
- T39 Inventory-source Outbox recovery passed **1/1** on a real PostgreSQL +
  RabbitMQ disposable batch after increasing only the seeded-queue poll to two
  minutes. It drained 512 seeded events before target publication. The follow-up
  broker channel-loss/nack redelivery test now also passes **1/1** after 335
  migrations and Development Seed:
  `backend/Tests/Integration/TestResults/inventory-t39-broker-requeue-fixed-20261212.trx`.
  Broker `Redelivered` and transport identity are verified; the real Worker
  processes once and Inventory/Ledger effects remain unchanged. The failed
  first assertion is superseded test history, not a production defect.

Mission remains **NOT COMPLETE**. Continue with outstanding requirements in
the Closure Ledger, reusing the canonical Development database when its
approved runtime credentials are restored and grouping clean-state work into
bounded disposable batches. Preserve all current source and evidence.

## Historical T39 Outbox recovery — 2026-12-12

The first T39 retry assertion expired after four seconds while the worker was
draining the seeded queue. The fresh migrated/seeded real PostgreSQL + RabbitMQ
run with a bounded two-minute poll passed **1/1** in 1:19:
`backend/Tests/Integration/TestResults/inventory-t39-stock-outbox-20261212b.trx`.
Worker logs show five 100-message batches and one 12-message batch before the
target events reached Published. StockIssued remained Pending during broker
outage, then published after recovery; the Project fact/Inbox remained exactly
once and Inventory movement, valuation and pre-existing nonzero accounting
facts/journals were unchanged after duplicate delivery. This proves the
Inventory-source Outbox recovery boundary for this fixture. Consumer-channel
loss/nack redelivery was verified in the later current-status entry above. The
overall mission remains **NOT COMPLETE**.

Temporary RabbitMQ was removed, disposable PostgreSQL cleanup completed, and
Docker volume count remained 71. Remaining mandatory gaps are listed in the
Closure Ledger, including browser revocation/recovery, owner financial/reversal
oracles, larger IN33 and employee-effort measurements, remaining IN34 drills,
migration-upgrade/RLS verification, consumer-crash redelivery, and final
affected release gates. D13/D14 remain governed decisions; IN29 is deferred
and non-blocking; IN35 requires human operational acceptance.

## Historical Ledger Outbox recovery evidence

The real-worker broker recovery test passed **1/1** on fresh migrated/seeded
local PostgreSQL with temporary RabbitMQ:
`backend/Tests/Modules/Ledger/TestResults/inventory-outbox-recovery-ledger-20261212.trx`.
It proved a Ledger outbox row remains Pending during broker outage and publishes
after recovery without duplicate journals/outbox rows. It is a Ledger invoice
event, not StockIssued; the later Inventory-source Outbox and broker
redelivery evidence is recorded in the opening current block. The temporary
broker left Docker volume count at 71.

## Historical T39 evidence — duplicate delivery before broker redelivery

The real Projects Worker integration now receives the persisted `StockIssuedV1`
message through RabbitMQ twice. The fresh migrated/seeded acceptance passed
**1/1**: one Project cost fact and Inbox receipt, with Inventory movement,
valuation, pre-existing nonzero accounting facts and posted journals unchanged.
TRX: `backend/Tests/Integration/TestResults/inventory-t39-rabbit-asserted-20261212.trx`.
The disposable Rabbit container was removed without creating a volume. This
proves broker duplicate delivery only. The later broker channel-loss/nack test
above completes the bounded redelivery oracle; overall mission gates remain
open.

## Latest T32 update — FixedAssets source allocation

The approved Inventory capitalization candidate is now allocated to an
existing same-entity EGP asset book. PostgreSQL assertions prove the book's
original cost increases by exactly 200 EGP and one Acquisition transaction
references the candidate allocation. T30/PJ45 paired run passed **2/2**:
`backend/Tests/Integration/TestResults/inventory-fixedassets-allocation-t32-20261212.trx`.
T32 is PASS for its bounded stated oracle; broader Ledger and owner matrices
remain open. Overall mission remains **NOT COMPLETE**.

## Superseded execution snapshot — before T39 redelivery and checkpoint push

### Fresh continuation results

- At that snapshot, the candidate was a dirty tree based on
  `763c55dfe0f93feb904765cdb5c231c79eb92045`; subsequent T39 acceptance and
  pushed checkpoint evidence are recorded above.
- Fresh migrated/seeded PostgreSQL batch passed T29/T30/T33 **3/3** and the
  focused 1,000-position/concurrent movement T40 oracle **1/1**. T40 finished
  Posted with all 1,000 lines counted, zero variance and on-hand 9 after eight
  concurrent receipts at the same position; overlapping entry/movement was
  6,453.7 ms. Exact TRXs are recorded in the Closure Ledger and Checkpoint.
- A separate seeded run passed Inventory **32/32**. Inventory tests in that
  run deliberately left a negative-stock movement in their disposable tenant;
  running the aggregate-rebuild test afterward failed closed on that new
  negative position. This is test ordering/fixture contamination, not a rebuild
  success. A clean seeded runtime then passed the independent IN34 aggregate
  rebuild oracle **1/1**, including stale/missing repair, idempotence and
  reservation conservation.
- Disposable runner cleanup succeeded after each batch; Docker volume count
  remained 71. No shared development database, credentials or RLS were changed.
- Remaining engineering scope is substantial: broker/outbox redelivery,
  lock-wait/repeated performance and user-effort evidence, browser revocation
  and transition recovery, cross-owner acceptance gaps, migration-upgrade/RLS
  and stuck-transfer recovery drills, final affected gates and complete ledger
  reconciliation. D14 value-only correction requires its locked accounting
  policy; IN29 is a non-blocking governed deferral and IN35 remains a human gate.

At that snapshot, mission disposition was **NOT COMPLETE** and changes were
uncommitted. The dated 2026-12-11 blockage narrative below is historical and
superseded for runtime availability: local disposable PostgreSQL
acceptance ran successfully, while the canonical shared Development endpoint
`127.0.0.1:15432` still refused TCP.

- T35's stock-read error path was defective: failed balances queries appeared as
  an empty inventory. Overview/Stock now show an Arabic/English recoverable
  failure state. A real seeded browser test returned controlled HTTP 503,
  asserted the empty state was absent, retried the actual API, then asserted
  HTTP 200 and visible seeded balances. Result **1/1**; inspected screenshots:
  `artifacts/test-results/inventory-acceptance-20261212-final/screenshots-recovery-final/14-stock-load-error-ar.png`
  and `15-stock-load-recovered-ar.png`.
- Current full Inventory browser run: **13/14**; all pre-existing journeys
  passed. The new journey reached the expected recovered rows but the test
  selector failed strict mode because the SKU correctly appears in three
  stock-status/location rows. The selector was corrected and the T35 journey
  passed **1/1** separately. Do not describe this as one-run 14/14; all 14
  scenarios have current passing executions across the full run and targeted
  correction run.
- Fresh migrated/seeded local PostgreSQL batch applied **335 ordered scripts**
  from **29 manifests** with separate admin/runtime credentials and runtime
  role `erp_app`. Results: Inventory **32/32**, Ledger **56/56**, focused
  Inventory owner/security integration **5/5**, balance rebuild **1/1**;
  Manufacturing unit regression **20/20**. The focused 5/5 contains T30, T33,
  T46 and two transfer/count authorization cases. TRXs are in
  `artifacts/test-results/inventory-acceptance-20261212-final/backend/`.
- T29/T30/T33 now pass **3/3** together on fresh migrated/seeded PostgreSQL
  (`backend/Tests/Integration/TestResults/inventory-financial-seeded-20261212.trx`).
  T29 proved exact partial supplier credit amounts, a posted balanced Ledger
  journal and persisted supplier-return/credit-note lineage without an
  Inventory movement. It exposed and fixed a Purchasing bug where a commercial
  return with no Inventory operation completed without a return link.
- Latest seeded T46/IN33 passed **1/1** in 47 seconds on
  `acceptance_inventory_t46_final_seeded_20261212`:
  1/20/100/500 receipt transactions took **684.3/1,468.0/5,844.8/26,716.8 ms**
  and issued **49/676/3,316/16,516** measured database commands; 8/8
  hot-product commands committed. `EXPLAIN ANALYZE BUFFERS` used the backward
  tenant/entity sequence index on the 631-row fixture and returned 100 rows in
  0.177ms. This is one bounded sample, not p95/p99 or production capacity.
- The acceptance runner was verified with no fixed disk-space floor,
  test-ID-owned bind storage, auto-removed container and `finally` cleanup.
  Latest acceptance left no owned container or data directory; Docker volume
  count stayed at 71. The earlier 10 GiB and missing-runtime statements remain
  historical only.
- Two focused fresh-PostgreSQL batches then passed Purchasing recovery/policy
  **5/5** (QA-11b–e, QA-12) and Quality owner recovery **2/2** (QA-13/14).
  Exact TRXs: `backend/Tests/Integration/TestResults/purchasing-recovery-final.trx`
  and `backend/Tests/Integration/TestResults/inventory-quality-recovery-final.trx`.
  The Quality run applied/verified 335 migrations and Development Seed; both
  disposable runs cleaned their owned paths and left volume count at 71.
- Remaining mandatory engineering queue includes the unproven T39 broker
  redelivery coupling, T38/T40, T44/T46/T48 gaps,
  outstanding owner financial/lineage cases, browser authorization/revocation
  and recovery gaps, IN33 repeated/large workload and effort measurement, and
  IN34 stuck-transfer plus governed value-mismatch drills. IN24 is limited by
  the unresolved explicit D14 FIFO value-only revaluation policy; IN29 remains
  a non-blocking deferred capability. IN35 is separate human operational
  acceptance. No production capacity or module completion is claimed.

The exact current source is still an uncommitted dirty workspace based on
`763c55dfe0f93feb904765cdb5c231c79eb92045`. Full current-SHA release rebinding,
manifest/checksum refresh, final commit/push and human IN35 approval remain.

## Latest continuation — count movement ordering and local runner policy (2026-12-11)

The acceptance runner no longer imposes the fixed 10 GiB free-space gate. It
uses an owned temporary bind directory, verifies writeability and exact
ownership, starts the disposable PostgreSQL container with `--rm`, and cleans
the exact container/storage in `finally`; actual PostgreSQL allocation/startup
errors remain failures. The prior 10 GiB refusals below are historical
observations and do not describe current runner policy.

The physical-count snapshot and each count-entry observation now persist the
Inventory movement-sequence watermark. Snapshot, line entry, scanner entry,
and batch entry serialize against the transactional per-entity sequence row;
posting and count reads reconcile only movements after the snapshot through
the line's observation boundary. Legacy sessions with null watermarks retain
the timestamp fallback. T17 now also covers a movement after line observation:
that movement remains in stock while the count variance is calculated against
the observed balance. Integration Release build passed **0 warnings / 0
errors**; Inventory database-independent tests passed **13/13** and
Manufacturing tests passed **20/20**. The full Inventory suite attempted 19
PostgreSQL cases, each stopped before execution because
`TODIR_INVENTORY_TEST_CONNECTION` is unset; no PostgreSQL or browser acceptance
is claimed. `127.0.0.1:15432` refuses TCP; native PostgreSQL port 5432 accepts
TCP, but the already-authorized application connection previously failed
authentication and no approved alternate credential is available. No
database, container, volume, credential, or RLS state was changed.

**Next executable action:** continue the individual Closure Ledger with
database-independent requirements and prepare final affected verification.
When the existing Development database has a valid authorized connection,
run the migrated T17/IN16 fixtures and the remaining PostgreSQL/browser queue;
do not create a database/container per test or reset credentials. Mission
disposition remains **NOT COMPLETE**.

## Earlier status evidence (superseded by the latest continuation) — 2026-12-11

Mission disposition remains **NOT COMPLETE**. No commit, push, PostgreSQL
acceptance, real-stack browser acceptance, IN35 approval, or production
readiness is claimed.

### IN03 closure evidence

The ledger's stale `NOT RUN` for IN03 is now `PARTIAL`. A compiled PostgreSQL
oracle creates WarehouseOnly, Locations and HierarchicalLocations warehouses
in the same legal entity, checks default/detail-location behavior, builds a
four-level location tree, receives stock through each mode, and asserts each
balance. Release integration build passed with **0 warnings / 0 errors**;
PostgreSQL execution remains outstanding.

### Serial lifecycle ledger correction

IN14 was incorrectly left `NOT RUN` despite the historical T15 PostgreSQL
serial duplicate/issue fixture already recorded in the ledger. It is now
`PARTIAL`: the current fixture additionally queries the persisted serial after
issue and asserts `Issued` with no current warehouse/location; the current
Integration Release build passed **0 warnings / 0 errors**, but PostgreSQL was
not available to execute the expanded assertion. This does not establish
current-candidate runtime acceptance.

### Latest verified implementation delta

- IN26's required per-warehouse Putaway OFF/ON control is now implemented with
  default-off persistence for old/new warehouses, version-checked API,
  authorization, audit/outbox, and `SuggestPutawayAsync` suppression while off.
  The authorized warehouse UI can configure it and states that disabled receipts
  use the selected/default location. PostgreSQL assertions cover off→on→stale
  version rejection→off; they compile but remain unexecuted. Integration
  Release build **0 warnings / 0 errors**, typecheck, frontend **323/323**,
  frontend architecture/localization, API contract (**59 Inventory paths**),
  manifests (**31**), DB policy (**8 scripts**) and migration policy (**337 SQL
  files**) pass. IN26 remains `PARTIAL` pending actual migration/runtime/browser
  acceptance.

- Inventory picking suggestions now exclude inactive or already expired lot
  balances using the repository clock, in addition to the existing movement
  guard that rejects an expired-lot issue. The T13 PostgreSQL oracle checks a
  pre-expiry receipt, no-effect expired issue rejection, and that suggestions
  include only the unexpired lot. The cross-domain scanner ambiguity correction
  also remains in the current candidate. Release integration build is **0
  warnings / 0 errors**; the two added PostgreSQL assertions are compiled but
  not executed, and authorized scrap reconciliation is still open.

- Scan identity resolution now checks Catalog and Inventory-owned identities
  together. A product SKU that also matches an active location barcode is
  rejected as `inventory.scan_ambiguous` instead of silently selecting the
  product. The PostgreSQL scanner fixture now creates this cross-owner
  collision and separately verifies session/location ambiguity and stable
  retry behavior. After the change, Inventory non-PostgreSQL tests passed
  **13/13** and the Integration Release build passed with **0 warnings / 0
  errors**. The PostgreSQL assertion is compiled, not executed; INV-28, IN28 and
  T44 remain `PARTIAL`.
- The execution host still has no configured approved Inventory test/admin
  connection: `127.0.0.1:15432` refuses while native port `5432` accepts TCP.
  Docker Engine responds at **29.2.1**; free space is **9.15 GiB on C:** and
  **3.30 GiB on D:**, below the runner's 10 GiB minimum. No DB, credentials,
  container, volume, or RLS changes were made. This blocks real PostgreSQL and
  browser acceptance for this continuation, not the remaining DB-independent
  implementation queue.

- IN27 now has per-warehouse picking policy, default disabled for both fresh
  and existing warehouses, optimistic version control, audit/outbox evidence,
  and API enforcement that returns pick suggestions only when enabled. Direct
  issue remains available while disabled. The warehouse create/manage UI has
  Arabic/English controls. PostgreSQL acceptance covers off→on→off suggestions
  and direct issue, but is compiled only because no approved database
  connection is available. Current gates after these edits: TypeScript passed;
  frontend tests **323/323**; frontend architecture fixtures/localization
  passed; OpenAPI validation passed (**Inventory 58 paths**) and API drift
  passed (**64 paths**); migration policy validated **336 SQL files**;
  database policy validated **8 bootstrap scripts**; module manifests
  validated **31**; Inventory non-PostgreSQL tests **13/13**; Integration
  Release build **0 warnings / 0 errors**.

- Opening history now filters `Opening` movement rows at the PostgreSQL query
  before stable cursor pagination; the UI can load older records, shows the
  operational date rather than an internal UUID, and resets on entity switch
  or after a new opening. A PostgreSQL filter assertion is compiled but not
  executed.
- Opening draft management and posting permissions are separate in the UI.
  Manage-only users can create/check a draft; posting is exposed only to users
  with the post permission. Opening date defaults use the local calendar.
- Opening and scanner retry keys use the session-draft namespace and recover
  legacy keys; sign-out clears session-bound form/recovery drafts.
- Verification after the latest frontend changes: root TypeScript passed;
  frontend tests **323/323**; frontend architecture fixture and localization
  checks passed; OpenAPI validation passed (**Inventory 57 paths**); API drift
  passed (**64 paths**); migration policy passed (**335 SQL files**); database
  policy passed (**8 bootstrap scripts**); module manifests passed (**31**).
  After the latest backend changes, Inventory non-PostgreSQL tests passed
  **13/13**, Manufacturing tests passed **20/20**, and Integration Release
  build passed with **0 warnings / 0 errors**. Root TypeScript typecheck,
  frontend architecture fixtures and localization verification passed after
  the current frontend changes. PowerShell parser validation passed for all
  four acceptance/recovery scripts. The expanded T30 PostgreSQL assertions
  compile but have not run.
- A local `app-shell.spec.ts` run executed **8** tests: **4 passed / 4 failed**.
  The session-expiry draft-clearing case passed. The failing cases covered
  unrelated shell/settings/navigation expectations and had no running API at
  `127.0.0.1:5080`; this is not real-stack browser acceptance and is not
  reported as a product pass. The frontend unit/type/architecture results
  above remain valid for their tested source.
- Current local runtime diagnostics: Docker Engine **29.2.1** is responsive,
  with **0 containers** and **71 existing volumes**; none was created or
  removed. Docker reports Linux root `/var/lib/docker`; the runner resolves
  the local Docker storage drive through Docker Desktop's configured VHDX.
  TCP `127.0.0.1:15432` refuses. The last authenticated probe of native
  PostgreSQL 17 at `127.0.0.1:5432` returned SQLSTATE `28P01` for the approved
  application credential. C: currently has **9.16 GiB** and D: **3.30 GiB**
  free, below the runner's 10 GiB preflight. No credentials, databases,
  volumes, RLS, or shared business data were changed.
- The runner source uses `docker run --rm`, a test-ID-owned temporary bind
  mount, cleanup in `finally`, and refuses creation below 10 GiB. A fresh
  guarded invocation identified active Docker storage on C: and refused before
  creation at 9.16 GiB free. It verified no new test storage, no container
  change (0 present) and no volume change (71 present). This proves safe
  rejection only; successful disposable execution and repeated-run cleanup
  remain unverified. Legacy-name cleanup now requires exact disposable and
  test-ID labels before it can remove a container or its anonymous volume.
- Manufacturing now rejects cost facts outside the legal entity base currency
  because the current owner contract carries no immutable FX/base-amount
  snapshot; this prevents a later Inventory-to-Ledger failure from stranding a
  prepared output. T30 also asserts that unallocated Loss cost cannot be
  capitalized into Good output and creates no output/Inventory operation. The
  repository now repeats the allocation eligibility check and verifies the
  source-cost snapshot under the production-order row lock during intent
  creation, serializing it with cost-fact writes. Exact replay for an existing
  foreign-currency fact remains idempotent, while new unsupported facts are
  rejected before persistence. The fail-closed co-/by-product policy remains
  in force. Transitions to `complete`/`cancel` are blocked while output intent
  is Pending/Unknown; T30 asserts both errors before continuing Inventory
  recovery. Scrap reports now take the same order lock, reject new reports for
  terminal orders, return exact replays without duplicate quantity, and reject
  changed-payload reuse of the key. New cost facts are rejected after close or
  cancel while exact prior replay remains read-only. T30 asserts these paths,
  including a partially produced then cancelled order. Manufacturing tests
  pass **20/20** and the Integration Release build passes with **0 warnings / 0
  errors** after the current source change; the expanded PostgreSQL assertions
  remain compile-only. A governed provisional/final cost adjustment path is
  still not proved; do not claim partial-cost completion from arithmetic policy
  tests.
- Continue the original individual Closure Ledger. PostgreSQL-backed T30/T33,
  migration/RLS, real browser, IN33 and IN34 remain open alongside the other
  PARTIAL/NOT RUN rows. Resume independent code/test work while local access
  is unavailable; no cloud CI or production environment will be used.
- The working tree is dirty on base
  `763c55dfe0f93feb904765cdb5c231c79eb92045`; there is no tested final SHA.

## Superseded historical execution notes

The dated notes below preserve prior findings and evidence. Older test counts,
API path counts, and next-action statements are historical and are superseded
by the authoritative state above.

The status below supersedes earlier continuation notes in this file. The
mission remains `NOT COMPLETE`; no commit or runtime acceptance is claimed.

### Latest verified delta — opening reference and T30 source review

- Opening batch `LegacyReference` is now immutable in the saved-line UI,
  persisted by the forward-only migration, and returned with movement history
  so the opening list displays the actual legacy reference instead of the
  internal batch ID. A PostgreSQL assertion covers the persisted history value;
  it compiles but has not run.
- T30 now has expanded assertions for partial/subsequent output, additional
  cost, alternate gram UOM, EGP, concurrent admission, replay recovery and
  actual Ledger rows/accounts. Manufacturing Release tests pass **16/16** and
  Integration Release build passes with **0 warnings / 0 errors**. Expanded
  T30 has not run on PostgreSQL. Co-/by-product receipts fail closed until the
  canonical configured allocation is wired through the Manufacturing owner
  workflow and reconciled to Inventory valuation.
- After the opening UI/API change, `pnpm run typecheck` passed, frontend tests
  passed **322/322**, frontend architecture/localization passed, all OpenAPI
  documents validated (Inventory **57 paths**), API drift validated **64
  paths**, migration policy validated **335 SQL files**, database policy
  validated **8 bootstrap scripts**, module architecture validated **31
  manifests**, Release Gates validated **73 controls**, and DbMigrator and
  Integration Release builds passed with **0 warnings / 0 errors**. Focused
  Inventory costing/closure tests pass **13/13**.
- A full `InventoryTests` invocation contained PostgreSQL integration tests:
  **13 passed; 18 failed at fixture setup** because
  `TODIR_INVENTORY_TEST_CONNECTION` is unavailable. These are environment
  setup failures, not product assertions; they provide no PostgreSQL acceptance.
- Runtime evidence remains unchanged: Docker responds with **0 containers / 71
  volumes**, `127.0.0.1:15432` refuses TCP and C: has **9.18 GiB** free, below
  the disposable-runner's 10 GiB safety threshold. No shared database, volume,
  credential or RLS state was changed.
- The current worktree is dirty on base commit
  `763c55dfe0f93feb904765cdb5c231c79eb92045`; no final tested or pushed SHA
  exists. Continue with the executable Manufacturing owner allocation gap and
  the remaining ledger rows; do not claim IN18, T30, IN33 or IN34 complete.

- IN18 backend work now includes RLS-protected batch/line persistence, bounded
  create/read/preflight/correction/post APIs, canonical side-effect-free
  validation, stable per-line retry identity, already-committed-operation
  detection before correction, and correction audit. The API/OpenAPI and
  frontend client types/hooks are wired. A multi-line batch dialog now supports
  product/UOM selection, scoped warehouse/location choices, existing lot/serial
  selection, base-currency defaulting, preflight, localized row errors,
  correction and posting. The request key and row context are saved before
  create; after reload, an exact-key endpoint re-reads the batch in the current
  entity scope, applies warehouse authorization, verifies line identities, and
  reruns preflight. A missing batch restores the still-uncommitted draft with
  the same retry key; a stale saved batch ID falls back to exact-key lookup.
  Draft snapshots are scoped by legal entity and update as the operator edits.
  Edit/post actions remain disabled until recovery completes.
  Batch listing and file parsing are absent; clearing browser storage removes
  the client's request identity. Migration execution, independent financial
  reconciliation and real browser posting/retry evidence remain missing.
- IN34 runbook text was reconciled against current code: it now describes the
  batch permissions, preflight, correction, posting and session recovery, while
  explicitly preserving the browser-storage recovery limit, absent batch
  listing/CSV import, and D14 valuation-policy boundary. Incident drills
  have not run.
- Cost writes through Inventory API opening, direct receipt and adjustments
  now require `inventory.revaluation.manage`, separately from cost read. The
  opening batch checks the same permission for cost-bearing create, correction
  and post. Opening and receipt forms use the write permission to expose cost
  inputs. This source-level correction has not yet had runtime authorization
  acceptance.
- Current verification after these changes: Integration and Inventory Release
  builds passed with **0 warnings / 0 errors**; focused Inventory costing and
  closure tests passed **13/13**; root/frontend TypeScript typecheck passed;
  frontend suite passed **322/322**; frontend architecture and localization
  passed; API drift validated **64** paths; all nine OpenAPI documents
  validated, including **57 Inventory paths**. Migration policy validated 334
  SQL files; database policy validated 8 bootstrap scripts; Inventory costing
  and closure tests passed 13/13; backend architecture passed 23/23;
  Manufacturing tests passed 16/16; module architecture validated 31 manifests;
  Release Gates validated 73 controls; DbMigrator Release build passed with
  0 warnings/errors.
- PostgreSQL is not available through the configured development endpoint:
  Docker Engine responds at version 29.2.1 with **0 containers / 71 volumes**;
  TCP `127.0.0.1:15432` refuses connections. C: has **9.18 GiB** free, below
  the approved 10 GiB disposable-runner guard. No containers, volumes,
  credentials or databases were changed in this continuation.
- Do not run the PG integration fixture against the shared development DB: the
  fixture leaves additional stock operations and is intended for a migrated
  isolated acceptance database. Continue independent closure-ledger work; run
  migration, PostgreSQL, API/Worker, authorization and browser acceptance only
  after the approved runtime is available without resetting data or changing
  credentials.
- Current worktree is dirty on `763c55dfe0f93feb904765cdb5c231c79eb92045`;
  no final tested SHA exists.

## Current implementation checkpoint — opening recovery and integrity

- Added exact idempotency-key recovery for create-response loss and saved draft
  restoration when no batch exists. Batch snapshots are scoped to the current
  legal entity; changing the active entity cannot reuse another entity's local
  request state. A stale saved batch ID falls back to the same key.
- Extended the PostgreSQL integration oracle to prove lookup by key, tampered
  stored-payload rejection before stock/Ledger effects, rejection of direct
  transition of an incomplete batch to `Posted`, rejection of inserting a
  `Posted` header, and rejection of adding a line to a posted batch. These
  assertions compile but have not executed against PostgreSQL.
- Confirmed source-level branch/warehouse checks are applied across batch
  create, read-by-ID, read-by-key, correction, validation and posting. Actual
  permission/revocation acceptance remains pending.
- After the recovery and integrity-test changes: frontend typecheck passed;
  frontend tests passed **322/322**; frontend architecture/localization
  passed; API drift validated 64 paths; nine OpenAPI documents validated with
  57 Inventory paths; Inventory tests project built with 0 warnings/errors;
  focused Inventory unit/costing tests passed **13/13**. Release-gate controls
  validated 73, module manifests 31, migration policy 334 SQL files and
  database policy 8 bootstrap files. Backend architecture passed 23/23.
- Latest host checks remain unchanged: Docker responds with zero containers,
  PostgreSQL `127.0.0.1:15432` refuses TCP and C: has 9.18 GiB free, under the
  runner's 10 GiB guard. No database or Docker resources were modified; no
  real-stack or browser acceptance is claimed.
- Next work: finish independent review of Manufacturing output/WIP allocation,
  non-base historical UOM recovery and replay invariants; then continue the
  remaining executable Closure Ledger rows. IN18 remains PARTIAL until its
  migrations, RLS, value/Ledger and browser oracles run against PostgreSQL.

Status: `NOT COMPLETE — implementation evidence delivered for the verified bounded scope`

## Latest engineering continuation — 2026-12-11

- IN18 is now implemented at the Inventory backend source level: forward-only
  batch/line tables with forced tenant RLS, bounded 500-line requests, stable
  header/row identities, changed-payload rejection, resumable posting through
  the existing movement/Ledger path, and operation links for each posted row.
  The new PG fixture verifies a committed-row/lost-response replay and no
  duplicate stock effect. It is **not runtime-verified**; the required local
  PostgreSQL endpoint/credentials remain unavailable based on the latest
  recorded diagnostics. Import preview/correction, independent batch
  reconciliation and actual UI/browser acceptance remain open, so IN18 stays
  `PARTIAL`.
- T30 was strengthened after an independent source review identified that its
  normal path did not re-evaluate multiple partial outputs. The fixture now
  receives 20 PO units for a 20-unit BOM requirement, issues 10, posts 6 kg
  output, then issues and consumes 10 further material units before normal 2 kg
  output and final 2 kg lost-response recovery. It independently checks both
  material issue valuations, the sum of actual cost facts, all three saved
  output/Inventory valuations, and exact non-empty Ledger counts (six facts,
  six journals, twelve lines). The Integration project Release build passes;
  PostgreSQL execution is pending.
- Verified after these source changes: Inventory and DbMigrator Release builds
  pass with 0 warnings/errors; Integration Release build passes with 0/0;
  focused Inventory unit slice passes **13/13**; OpenAPI validation passes for
  all nine contracts with **54 Inventory paths**; `git diff --check` passes.
  No real-stack, migration upgrade, API, Worker, or browser gate is claimed.
- The independent Manufacturing reviewer found no evidenced admission-lock
  race in `ReportOutputAsync`; the PostgreSQL concurrency oracle remains
  necessary. The review did identify still-open evidence for between-output
  additional material costs, non-EGP base currency, and injected full-flow
  lost-response recovery. These remain T30 partial work; do not infer extra
  cost from an unbalanced manual cost fact.
- Current source is dirty on base
  `763c55dfe0f93feb904765cdb5c231c79eb92045`; this is not a tested commit SHA.
  Continue the existing Closure Ledger queue. IN24/D14, non-blocking IN29, and
  human IN35 remain distinct boundaries.

## Authoritative current continuation — 2026-12-11 (latest local verification)

### Follow-up verification and IN24 correction

- Corrected IN24 from `PASS (bounded)` to `PARTIAL`: the earlier PostgreSQL
  fixture proves immutable reversal history only, not value-only revaluation.
  The current schema has no value-only revaluation record/command and FIFO has
  no layer-value adjustment representation. D14 records the minimum unresolved
  financial policy: current-layer versus historical recalculation basis and
  deterministic allocation/rounding residuals. This is kept separate from
  unrelated engineering execution.
- Re-ran the Inventory unit/costing selection: **13/13 passed**. The three
  disposable/recovery PowerShell files parse and `git diff --check` passes.
- Re-ran the approved disposable runner with a new exact test ID. It refused
  before creating resources because C: remained at **9.68 GiB** free, below the
  10 GiB guard. Docker remained at **0 containers / 71 volumes**. No PostgreSQL
  integration or repeat-run volume-cleanup claim is made from this refusal.
- Independent T21 review found a real policy-transition bypass: a direct-
  confirmation variance could remain `Approved` after the policy became
  approval-required. The count now stores approval-policy and approved-count
  versions; policy reads/saves serialize transactionally, stale direct approvals
  return to `PendingApproval`, posting requires current independent provenance,
  and the actual line operational date is checked against cutoff. A deterministic
  PostgreSQL regression covers the transition, effect-free rejection, reviewer
  approval and single posting. New forward-only migration adds provenance
  columns. Inventory and Integration Release builds pass with 0 warnings/errors;
  the PostgreSQL test compiles but has not executed on this host.
- Added further independent PostgreSQL oracles: T03 exact receipt/issue replay
  and changed-payload conflicts with no effect-count changes; T07 proves the
  non-valuated receipt/issue creates no valuation or Ledger rows; T11 proves a
  short transfer receipt leaves the unreceived quantity in transit and an
  over-receipt attempt has no persisted side effects; T14 reloads an unreceived
  lot and serial and verifies zero quantity/null location plus truthful dates.
  The updated Integration Release project builds cleanly; these tests remain
  runtime-unverified because the local database gate is not available.

This section supersedes earlier 2026-12-11 working-tree notes below. Current
HEAD is `763c55dfe0f93feb904765cdb5c231c79eb92045`; the worktree is dirty, so
there is no final tested commit SHA. Earlier T30/T33/T46 and Inventory 29/29
results remain historical evidence for their recorded SHAs only.

### Changes and findings in the latest continuation

- Manufacturing output destinations now come from a backend read contract that
  filters active warehouses by plant warehouse scope and the actor's
  branch/legal-entity `manufacturing.execution.manage` permission. The output
  mutation rechecks the selected warehouse branch and plant scope. Receiving
  location choices exclude inactive, hidden, and non-receivable locations.
- Output UOM choices use the exact UTC-midnight effective instant used by the
  backend (`effective_from <= instant < effective_to`). The legal-entity UOM
  cache key and operation attribution remain scoped.
- The current T30 fixture creates an isolated plant scope and asserts that an
  out-of-scope destination fails before any Inventory operation. This fixture
  compiles but has not been run against PostgreSQL.
- The Inventory OpenAPI document now includes the implemented multi-line
  transfer-document and physical-count scan routes; `api:contract` verifies all
  Inventory routes.
- The projection rebuild runbook now states the actual database-wide write
  interruption caused by its `EXCLUSIVE` table locks. The executable rebuild
  drill remains outstanding.
- Inventory output receipt now preserves owner-approved cost/currency and
  verifies the Catalog conversion snapshot before mutation; Manufacturing
  commit verifies persisted destination, unit, factor, cost and currency.
  Expanded T30/T33 assertions compile but remain unexecuted on PostgreSQL.
- Historical note at this checkpoint: opening was single-row only. Superseded
  by the current batch API/manual multi-line dialog and updated runbook above.
  Initial create-response loss without a returned batch ID remains unrecoverable
  through a list-by-key API; CSV import is absent. Value-only revaluation is
  still unavailable and remains governed by D14, not an assumed implementation
  choice.
- The optional conversion-factor serialization test initially asserted the
  wrong JSON casing. The assertion now matches the actual default serializer
  contract and passes.
- Independent skill review found one actual runner ordering defect: free-space
  preflight ran before cleanup of a verified stale test-ID-owned bind mount.
  The runner now verifies ownership, removes only that test ID's stale
  container/data, then checks free space before creating a new container. It
  also recognizes the exact legacy test container names and removes only an
  anonymous local volume mounted solely by that stopped PostgreSQL test
  container. Named/shared volumes and running containers fail closed.
- PowerShell mock-engine checks proved both branches: the exact legacy test
  container plus its exclusive anonymous volume were cleaned before the
  10 GiB guard refused creation; when the same volume had a second container
  user, cleanup refused and preserved both. No mock run touched real Docker.
  Real-Docker preflight still refuses safely at 9.68 GiB with 0 containers and
  71 volumes unchanged.

### Verification after these changes

- Inventory non-PostgreSQL suite **13/13**; Architecture **23/23**; Manufacturing
  unit suite **16/16**.
- Integration Release build succeeded with **0 warnings and 0 errors**.
- Frontend typecheck, frontend architecture fixtures/boundaries, localization,
  API drift (64 generated paths), module manifests (31), and API contracts
  passed. Inventory OpenAPI validation reports 51 paths.
- Playwright discovery lists **10** Manufacturing journeys; no browser journey
  was executed in this continuation.
- A full Inventory test invocation is **not accepted**: 12 unit tests passed,
  while 17 PostgreSQL cases failed closed because
  `TODIR_INVENTORY_TEST_CONNECTION` was absent. The filtered non-PostgreSQL
  Inventory suite now passes **13/13** after the new serialization check.
- All three disposable/recovery PowerShell scripts parse successfully and
  `git diff --check` passes. The runner's preflight was exercised; it started
  no PostgreSQL container because free C: space is below its 10 GiB minimum.

### Runtime boundary and next action

Docker Engine responds (29.2.1), but there are no containers; all 71 existing
Docker volumes were preserved. The guarded disposable runner was invoked with
a unique test ID and correctly refused before creating resources: C: had
**9.68 GiB** free, below the required
10 GiB disposable-runner preflight. Port 15432 refuses connections. Native
PostgreSQL 17 listens on 5432, but the documented admin credential is rejected
with SQLSTATE `28P01`; PostgreSQL 18 is stopped. The Compose configuration also
requires a RabbitMQ secret that is not configured. No database, credential,
volume, or RLS change was made. Do not bypass the guard or use the failed native
credential.

Before/after Docker inventory around the refused runner invocation was
unchanged: **0 containers, 71 volumes**. The per-test runner cleanup path itself
therefore remains unexecuted on this host until the free-space preflight passes.

The next executable action is to continue database-independent closure work,
then implement and verify the canonical missing opening-batch/recovery and
value-only revaluation paths, resolve remaining Closure Ledger rows, and rerun
the expanded T30/T33 and IN34 mismatch drills plus real browser journeys when
the local PostgreSQL and disk prerequisites are available. Mission status
remains `NOT COMPLETE`; IN29 is a governed
non-blocking deferral and IN35 remains human operational acceptance.

## Current working-tree continuation — 2026-12-11

This uncommitted candidate is based on `763c55dfe0f93feb904765cdb5c231c79eb92045`;
it has no source commit SHA yet. The earlier `d60f8914f0dd69b298841d9844e9096670a93483`
T30/T33/T46 results remain valid historical bounded evidence, not verification of
this candidate.

An independent Manufacturing review found that co-/by-product receipts could
receive zero value, and Good receipts could consume all batch cost despite other
economic outputs in the formula. The candidate now fails closed before creating
an Inventory receipt for unsupported co-/by-product/loss allocations, and also
rejects Good output when no positive actual cost source exists. T30 now includes
real PostgreSQL assertions for no-cost output and unallocated primary/by-product
rejection with zero output rows and zero Inventory operations. The expanded test
compiled, but has not been run against PostgreSQL. The exact policy boundary is
recorded as D13; Module 26 §§6605 and 6611 require a versioned approved allocation
policy and explicit residual handling, and none is bound to the Inventory receipt.

The current E2E source also corrects lost-response recovery to ship only its newly
created draft and removes an accidental repeated warehouse selection. Current
post-change local checks: Manufacturing **16/16**, Inventory costing/closure
**12/12**, Architecture **23/23**, Integration Release build **0 warnings and
0 errors**, frontend typecheck PASS, and Playwright discovery **12/12**. These do
not replace real-stack T30 or browser execution.

The disposable runner refused PostgreSQL creation because Docker storage drive
C: had **8.17 GiB** free, below its 10 GiB threshold. The guard left containers
at **0**, Docker volumes at **71**, and no owned acceptance data directory.
Approved project Database connection environment variables and the real-stack
seed password are unset. The shared Docker volumes and native PostgreSQL data
were not changed. Continue DB-independent requirements; rerun PostgreSQL/API/
browser cases only after an approved existing project connection is available
or free Docker storage reaches the guarded threshold through a safe authorized
operation.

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

## Current execution continuation — 2026-12-11 (dirty candidate)

Manufacturing output-cost allocation now rejects empty currency, missing or
non-positive approved cost, and a currency that differs from the actual cost
facts. The remaining-cost calculation includes value already committed to
Inventory outputs plus prior explicit allocation records, so the same WIP
cannot be capitalized twice. T30 now asserts rejection of a USD allocation
against EGP cost and of allocating the full cost again after a valued partial
output, with no new allocation rows. Current focused checks: Manufacturing
**16/16**; Integration Release build **0 warnings / 0 errors**. The T30
PostgreSQL fixture is compiled but not executed.

The disposable acceptance runner's actual low-space guard was exercised with
9.18 GB free on C:. It rejected before creating data and left Docker unchanged
(0 containers, 71 volumes); no temporary data directory remained. A successful
repeat run could not be executed safely below the required 10 GB threshold.
The existing Development configuration still targets refused `127.0.0.1:15432`;
the native PostgreSQL listener on `5432` accepts TCP, but the approved runtime
credential previously failed with SQLSTATE `28P01`. No credentials, database,
container, volume, or RLS state were changed.

The backend and frontend architect skills now explicitly clarify that a
user-authorized combined mission may change both layers and that frontend-only
diff isolation does not reject authorized backend files in a combined mission.
Module ownership still determines the implementation location.

Current source is a dirty worktree based on `763c55dfe0f93feb904765cdb5c231c79eb92045`;
these changes have no commit identity yet. The full mission remains
`NOT_COMPLETE`; D13 (versioned Manufacturing co-/by-product policy) and D14
(Inventory FIFO value-only revaluation policy) remain exact owner decisions,
while the rest of the individual Closure Ledger remains active.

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


### Continuation update — 2026-12-11

- T07's exact seeded Service-profile rejection oracle is now included in the PostgreSQL test source. It snapshots Inventory operation, movement, valuation, accounting-fact, journal-entry and outbox counts and asserts zero changes after the expected rejection. Release build and Inventory focused tests compile/pass; PostgreSQL execution remains required.
- Current local checks after that test change: Inventory non-PostgreSQL costing/closure tests **13/13**; Manufacturing module tests **16/16**; Inventory Release build **0 warnings / 0 errors**; frontend TypeScript typecheck passed; `git diff --check` passed. No PostgreSQL fixture or browser acceptance is claimed.
- Rechecked authorized local connection sources without exposing secret values: no TODIR/PostgreSQL connection environment variables and no matching .NET User Secrets; Development app settings provide `erp_app` for `todir` on `127.0.0.1:15432`, which refuses TCP. The same configured runtime credentials on the responding native PostgreSQL `127.0.0.1:5432` fail authentication with SQLSTATE `28P01`. Base app settings contain no usable connection string. Docker is responsive with 0 containers and 71 volumes; C: free space is 9.65 GiB, below the guarded 10 GiB disposable acceptance minimum. No shared database, container, volume, credential, or RLS state was changed.
- Independent T30 read-only review suggested an output admission race. Review of the whole service scope found the tenant/order session advisory lock is acquired before replay/cost reads and held across Inventory receipt and Manufacturing completion; the existing T30 oracle submits distinct concurrent outputs and asserts only one is admitted. No code defect is evidenced by this report. PostgreSQL execution is still necessary to validate lock behavior and performance.

This was the next action at that historical checkpoint and is superseded by the authoritative execution state at the top of this file: the opening batch entry/recovery UI is now implemented in source, while its PostgreSQL migration, API and browser acceptance remain open.
- Final check for this continuation: Integration Release build passed with **0 warnings / 0 errors** and Architecture passed **23/23** after the added Service-nature oracle. This still does not execute PostgreSQL-backed fixtures.
- T21 closure evidence improved: the candidate now has an exact old-observation cutoff oracle, a concurrent policy-save/post interleaving oracle, and a real API permission-revocation-between-approval-and-post oracle with effect-count checks and reauthorization recovery. Independent review found the repository's count/policy transaction locks serialize policy save and posting correctly, but runtime remains unverified. Integration Release build passed with 0 warnings/errors after these additions.
# Latest T32 update — FixedAssets candidate approval

The T30/PJ45 integration now approves the FixedAssets candidate created from
the valued Inventory receipt. A fresh migrated/seeded PostgreSQL run passed
**2/2**, including one accepted-candidate outbox event:
`backend/Tests/Integration/TestResults/inventory-fixedassets-review-t32-20261212.trx`.
Candidate allocation to an asset/book and reconciliation are still unverified;
T32 remains partial and the overall mission remains **NOT COMPLETE**.

# Latest T32 update — Inventory source to FixedAssets candidate

Extended PJ45 acceptance to create a real FixedAssets capitalization candidate
from two received Inventory units at 100 EGP each. The persisted candidate was
`InventoryInternalUse`, PendingReview, and captured 200 EGP carrying value,
EGP, quantity 2 and the source variant. Paired T30/PJ45 fresh PostgreSQL
acceptance passed **2/2**:
`backend/Tests/Integration/TestResults/inventory-fixedassets-t32-20261212.trx`.
T32 remains partial until review/allocation and asset-book reconciliation are
proven. Overall mission remains **NOT COMPLETE**.

# Latest execution update — PJ45 fixture verified

The PJ45 test fixture now selects its created variant's Catalog base UOM and
uses a business date on which that effective interval is active. The fresh
migrated/seeded paired T30→PJ45 run passed **2/2**; TRX:
`backend/Tests/Integration/TestResults/inventory-project-pj45-recheck-20261212c.trx`.
This closes the fixture failure and proves the bounded Projects issue-cost and
reversal consumer scenario. T32 remains partial pending FixedAssets integration.
No production code changed. Overall status remains **NOT COMPLETE** with the
remaining acceptance queue in the Closure Ledger.

# Current frozen candidate — 2026-12-12

Engineering disposition: **NOT COMPLETE — UNACCEPTED CHECKPOINT**. The
user-directed freeze stops implementation expansion and repeated regression
loops; it does not close the Inventory mission. The current coherent candidate
is based on `763c55dfe0f93feb904765cdb5c231c79eb92045` before checkpoint commit.

The final running PostgreSQL command completed. T30 passed. PJ45 failed because
its test-created Catalog product lacks the canonical Inventory UOM conversion
(`inventory.uom_conversion_not_available`); this is a fixture failure and does
not establish a production defect. Exact TRX:
`backend/Tests/Integration/TestResults/inventory-project-after-t30-final-20261212.trx`.

Preserved bounded results include Inventory 32/32, T29/T30/T33 3/3, T40 1/1
with 1,000 counted positions and 96 lock samples (maximum six blocked locks),
and the isolated IN34 projection rebuild 1/1. These results are not a full
mission acceptance. The Closure Ledger lists the remaining mandatory
functionality/evidence, including owner integration, broker recovery, browser
revocation/retry, scale and repeated performance, runbook drills and final
release gates. D13/D14 remain governed decisions; IN29 is deferred and
non-blocking; IN35 remains human operational acceptance.

No further tests were started for this checkpoint. See the top entry of
`INVENTORY_OPERATIONAL_EXCELLENCE_CLOSURE_LEDGER.md` for the consolidated
disposition and exact next executable work.

# Historical execution snapshot — superseded by authoritative frozen candidate state above

## Authoritative continuation state

Production behavior is unchanged from base
`f58528fc8527ede79ac23187390c5d8d44c99a93`; tested source commit
`b290f84bbf3f4f947c1fd1c8b688b5f2de7ce237` includes the T39 test-only delta, which passes
the broker channel-loss/nack redelivery scenario **1/1** after 335 migrations
and Development Seed. Release build passed with **0 warnings / 0 errors**.
TRX: `backend/Tests/Integration/TestResults/inventory-t39-broker-requeue-fixed-20261212.trx`.
The prior failing assertion compared two different identity domains; corrected
coverage proves transport identity stability on redelivery and checks the
business event identity against Inbox. Worker consumption was exactly once,
with unchanged Inventory and Ledger effects.

Disposable database/container cleanup succeeded; no containers remain and
Docker volume count is 71. Overall delivery remains **NOT COMPLETE** because
the other `PARTIAL`/`NOT RUN` mandatory ledger rows remain open. IN29 is a
governed non-blocking deferral and IN35 requires human operational acceptance.
No module completion or production certification is claimed.

At that execution snapshot the candidate was dirty and had no final commit
SHA. Recent exact acceptance evidence is recorded in the
Closure Ledger: Inventory **32/32**, Manufacturing **20/20**, focused integrated
owner/security/performance **5/5**, and Purchasing recovery/policy/concurrency
**5/5**, all on fresh migrated and seeded local PostgreSQL batches. The latter
Purchasing TRX is
`backend/Tests/Integration/TestResults/purchasing-recovery-final.trx`.

The latest run closed bounded shortage/partial transfer custody and Purchasing
stale-completion recovery, configured admission, concurrent receipt and
QualityHold return replay. It does not close damage disposition, coupled
multi-line batch broker redelivery, full Purchasing financial-credit
reconciliation, final browser transition-revocation, remaining cross-owner
oracles, full IN33/IN34, or final release gates. IN29 remains a governed,
non-blocking deferral; IN35 remains explicit human operational acceptance.

Use the top entry in `INVENTORY_OPERATIONAL_EXCELLENCE_CHECKPOINT.md` as the
active continuation point. Historical entries below are evidence history, not
the current completion state.

