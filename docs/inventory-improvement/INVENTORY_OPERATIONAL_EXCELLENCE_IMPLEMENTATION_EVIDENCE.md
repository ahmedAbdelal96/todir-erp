# Inventory Operational Excellence — Implementation Evidence

## Latest verified bounded closure — 2026-12-14

Tested implementation/test source: `df37576684d2644d87e2d2d1d5d1395a0f3df3f4`.
Ledger status is **109 PASS / 0 PARTIAL / 1 OWNER-APPROVED DEFERRED** among 110
engineering rows; no module-completion or production-certification claim.

- Disposable seeded PostgreSQL/real API/Vite/Chromium run
  `inv-final-five-row-closure-20261214` applied 345 ordered scripts / 31
  manifests and passed Playwright 2/2. It verified receipt/issue replay and
  recovery plus an Enter-key barcode scan after a lost response. Independent
  database checks show receipt effects `2 movements / 1 valuation / 1 fact /
  1 journal / 2 journal lines` unchanged on replay, issue effects likewise
  unchanged, and a scan replay increments count once. Owned container and bind
  directory were removed.
- The same issue journey confirms `InternalConsumption` is submitted and
  persisted. Focused PostgreSQL acceptance verifies every line's purpose,
  exact replay, changed-purpose conflict and zero duplicate stock/financial
  effects. Purpose is now documented as optional in the Inventory OpenAPI
  request schema, validated by the API contract gate.
- Legal-entity timezone now drives date-input defaults throughout Inventory.
  Formatter unit suite passed 11/11 with deterministic Cairo/New York boundary
  vectors; real-stack receipt compared both displayed date defaults with the
  entity timezone returned by `/api/v1/session/context`.
- Root/frontend typecheck, architecture fixtures, localization, Vite build,
  OpenAPI validation/drift and API Debug build passed after final source edits.
  The focused POS repeated-read test passed 1/1 with the valid signed test
  entitlement provisioned; prior unchanged POS functional evidence was reused.
- The five reconciled rows and evidence mapping are recorded individually in
  the Closure Ledger. IN29 and extended-capacity deferrals and human IN35 remain
  separate.

## Superseded acceptance snapshot — before final five-row closure

Verified implementation/test candidate: `ec0800483f0c95c85b8b75938c9dc6bf0f334cad`.
The only changes after its verification are this documentation, manifest and
checksum reconciliation.

- Final bounded acceptance reconciliation is **104 PASS / 5 PARTIAL / 1
  OWNER-APPROVED DEFERRED** among 110 engineering rows. New mappings close INV-18 from the factor-12 POS
  lifecycle plus the independently accepted Sales `UnknownLegacyOrigin` oracle;
  T36 from host-restart/revocation/authorized recovery; T38 from 20-line
  stable replay and changed-payload rejection for receipt, issue and transfer;
  and IN28 from product/location/lot/serial scan, ambiguity, replay and
  cross-entity 403 evidence. Exact latest runs and TRXs are in the current
  Checkpoint and individual Ledger rows. Remaining executable PARTIAL: INV-26,
  INV-28, T28, T44 and IN09. IN33 extended capacity is OWNER-APPROVED
  DEFERRED, not passed; IN29 and human IN35 are separately governed.
- Final count-selection real-stack browser test passed 1/1 in
  `inventory-count-default-final2-20261214`; Playwright `.last-run.json` says
  `passed` with no failures. The inspected Arabic screenshot shows an explicit
  warehouse choice for multi-warehouse users and no premature location field.
  The disposable runner left no owned test container or bind directory.
- The focused frontend edit was preceded by activation of root/frontend
  manuals, Product Engineering Principles, `erp-frontend-architect`, and
  canonical Module 13. Its Discovery/Pre-Code/Domain Safety review selected
  only trusted single-warehouse defaulting and explicit multi-warehouse choice.

- T25 passed using accumulated value-correction authorization evidence and a
  new real-stack browser case, `inventory-t25-cost-export-20261214`, 1/1 on a
  disposable runtime with 342 ordered scripts / 29 manifests + Development
  Seed. A cost-restricted clerk completed a one-unit receipt; persisted stock
  increased by one and exactly one movement was recorded. The form and receipt
  response disclosed no cost fields, history/balance CSVs included no valuation
  fields, and valuation read/export returned 403. The Arabic posted-result
  screenshot was inspected. Runner cleanup left no owned container or bind
  directory.
- The existing PostgreSQL test
  `ValueCorrectionApiRequiresScopedCreateAndIndependentApprovalWithoutChangingQuantity`
  passed in `inventory-final-d14-read-auth-retry-20261213.trx`; unauthorized
  value-correction creation returned 403 and wrote no correction row.
- Focused frontend navigation tests passed 21/21, including the system-surface
  platform-operability and explicit permission assertion. Frontend typecheck
  passed after the final E2E edit.
- The ledger is now **91 PASS / 19 PARTIAL** among 110 engineering rows.
  Remaining partial rows are INV-07, INV-10, INV-17, INV-18, INV-26, INV-27,
  INV-28; T28, T36, T38, T44, T48; IN05, IN09, IN18, IN28, IN31, IN33, IN34.
  IN29, capacity deferrals, and human IN35 remain separate. Status is
  `NOT_COMPLETE`.

## Earlier acceptance evidence — 2026-12-14 (before T25 closure)

- Reservation identity/recovery: the real-stack test
  `manual reservation recovers an uncertain commit without duplicating it or
  exposing source UUIDs` passed **1/1** in disposable runtime
  `inventory-reservation-ui-20261214` after 341 ordered migrations / 29
  manifests and Development Seed. It verified first-request server commit
  followed by a lost browser response, dialog closure and reload, exact
  request replay, changed-payload HTTP 409, one persisted manual reservation,
  one availability decrement, unchanged on-hand, and a human-readable source
  label without UUID disclosure. API, AnalysisWorker and Vite readiness were
  recorded; the harness stopped only its owned services, and disposable
  container/bind storage cleanup was verified.
- The initial rerun failed only because a dynamic `.last()` locator resolved
  to the still-open parent dialog after the nested Catalog picker closed. The
  assertion now verifies the parent form's selected product value. No product
  behavior was altered for this locator correction.
- INV-09 is PASS for manual/owner source identity, persisted reservation
  history and exact recovery. INV-24 is PASS for supported mixed-currency
  grouping plus independently reconciled valued opening/D14 amounts on their
  effective date. Ledger status is now **84 PASS / 26 PARTIAL** among the 110
  engineering rows. This remains **NOT_COMPLETE**; the 26 open rows, capacity
  deferrals, IN29, and human IN35 remain distinct.
- After the final test assertion edit, root/frontend TypeScript typecheck
  passed; Inventory frontend slice passed 13/13; frontend architecture
  boundaries/fixtures and localization verification passed. Node 24.15.0
  emitted the existing engine-version warning (repository requests 24.13.0).
- Because Platform lifecycle changes share authorization infrastructure, the
  affected Inventory API authorization suite was rerun against a fresh seeded
  disposable runtime `inventory-auth-regression-20261214`: **5/5 passed** in
  1m05s after 341 ordered migrations / 29 manifests. It reverified scoped
  balance/history/export, cost response redaction and export denial, transfer
  source/destination revocation and recovery, count post reauthorization, and
  denied-action no-stock-effects. TRX:
  `backend/Tests/Integration/TestResults/inventory-auth-platform-regression-20261214.trx`.
  Container and owned bind storage cleanup succeeded. The ledger now records
  **90 PASS / 20 PARTIAL** among 110 engineering rows; IN29 and IN35 remain
  separate decisions. Current-source authorization evidence also closes INV-14
  and T26 for supported scoped reads/transitions and revocation. Existing
  profile lifecycle PostgreSQL/browser assertions close IN04 for the documented
  stocked/tracking/valuation/negative-stock policies.

- Real-stack Playwright `inv-adjustment-queue-release-20261214` passed 1/1 on
  the latest Inventory UI candidate. It created and persisted a draft
  adjustment through the real API, asserted its status/business date/product
  in the browser without internal IDs, and verified both Arabic and English
  page title/subtitle. Fresh screenshots were inspected:
  `artifacts/test-results/inv-adjustment-queue-release-20261214/screenshots/inventory-adjustment-queue-business-context-ar.png`
  and `...-en.png`.
- The disposable runtime applied 340 ordered migration scripts across 29
  manifests and Development Seed, and its owned container/data path were
  cleaned. No shared database, credentials, RLS policy, or business volume was
  modified.
- After the latest module-lifecycle correction, Core scope/entitlement passed
  26/26 and IntegrationTests Release build passed with 0 warnings/errors.
  Architecture 23/23, Inventory closure 6/6, and focused Integration 5/5 are
  earlier bounded runs and are not represented as final-source regression.
  Frontend typecheck/build passed after the Inventory UI correction (existing
  Vite large-chunk advisory); final Playwright passed 1/1.
  Prior real-stack lot/serial lifecycle/history acceptance 1/1 and its
  inspected Arabic screenshots remain valid because traceability source did
  not change after that run.
- This evidence supports the visible adjustment queue row, not the full
  adjustment approval/post/audit journey. INV-05 and IN17 remain PARTIAL.
  Overall engineering disposition remains NOT_COMPLETE; capacity deferrals,
  IN29 and human IN35 remain separately identified.
- After the browser run, the durable module-lifecycle command's legal-entity
  scope parser and static analyzer findings were corrected. IntegrationTests
  Release build completed with 0 warnings/errors and focused Core tests passed
  26/26 afterward. These are compile/unit results only; they do not verify the
  command's PostgreSQL activation, entitlement-revocation, or retry behavior.
- Final repository gates on the current docs/source candidate: OpenAPI contract
  validation passed (Platform 66 paths; Inventory 70 paths), generated API
  drift passed for 66 paths, and migration policy validated 343 SQL files.
  The Inventory OpenAPI document now describes all five existing
  server-generated export routes; the Platform contract describes durable
  activation/go-live routes. The regenerated client passed typecheck and
  production build (2,409 modules; existing large-chunk advisory).

## Accelerated acceptance evidence — 2026-12-13

### Current UI correction and traceability acceptance

- Confirmed defect: lot and serial detail modals showed static placeholder
  movement rows and `Not available` source values instead of persisted owner
  history. Serial rows also showed raw lifecycle codes and appended `Available`
  even after issue. Replaced placeholders with filtered Inventory API movement
  history, translated movement/status labels, source module or legacy reference,
  signed RTL-isolated quantities, 25-row continuation, and loading/error/retry/
  empty states. No UUID source identity is rendered.
- Real-stack run `inv-group-a-trace-pages-20261213` passed 1/1 on a newly
  migrated/seeded disposable runtime (339 ordered scripts / 29 manifests).
  The scenario received a lot-tracked item (2), issued 1, and received/issued a
  serial-tracked item; PostgreSQL-backed API checks verified exact lot/serial
  source identities, quantities, and lifecycle. A second authenticated browser
  session opened list/detail views and read persisted receipt/issue history.
  24 additional small receipt movements created a 26-row lot history; the UI
  loaded the first 25 then the remaining row. The runner cleaned its owned
  container and data directory.
- Inspected Arabic detail screenshots:
  `artifacts/test-results/inv-group-a-trace-pages-20261213/screenshots/traceability-lot-detail-second-session-ar.png`
  and `.../traceability-serial-detail-second-session-ar.png`. The lot quantity
  and signed issue quantity are legible; the serial status reads `تم الصرف` and
  shows no current warehouse/location after issue.
- Post-change verification: frontend typecheck PASS; inventory slice tests
  13/13; frontend architecture and fixture gates PASS; localization PASS; API
  drift PASS for 64 API paths; Vite production build PASS (existing shared
  `grid`/`index` chunks exceed the warning threshold; no chunk-limit change or
  unrelated optimization was made).
- Reconciled exact accumulated evidence to PASS for INV-01, INV-04, INV-20,
  INV-21, T37, IN08, IN12, IN13, and IN30. The authoritative ledger now has
  **78 PASS / 32 PARTIAL**. INV-02 remains PARTIAL because the API has no
  human-readable document reference for every source identity; the UI therefore
  identifies the source module without exposing UUIDs.

Candidate base `249877aed3ffbb9207d500007cb7105d01e15c5e` matched
`origin/dev`. This section records the latest focused, local evidence; it does
not claim completion of Groups A–G.

- Builds: Release IntegrationTests and InventoryTests succeeded with 0
  warnings/errors; Debug API and AnalysisWorker succeeded with 0 warnings/errors.
  Frontend TypeScript check passed.
- Disposable runtime `inv-closure-fast-20261213`: 339 ordered scripts / 29
  manifests plus Development Seed. Five selected API cases were exercised;
  four passed in the first run. The physical-count export assertion failed
  because it expected `-1` text while the correct CSV emitted `-1.000000`.
  Only that assertion was corrected. On a new clean runtime
  `inv-closure-fast-retry-20261213`, the exact count API test passed 1/1. The
  resulting unique API cases passed 5/5 across these runs. The CSV response
  rejected an approved-but-unposted count with
  `inventory.count_not_posted`, then contained the persisted -1 variance after
  post. Branch authorization allowed in-scope balance/history/trace exports
  and denied out-of-scope warehouse exports, cross-entity reads, and valuation
  export without cost access.
- After reducing only the server-side export page chunk to 25 rows (no total
  result limit), focused `BranchActorReadsOnlyWarehouseScopedInventoryAndVisibleWarehouseList`
  passed 1/1 on fresh runtime `inv-export-pages-20261213`. It created one
  30-line receipt document through the Inventory API, then a branch-scoped
  actor exported its movement history. The CSV contained the header plus all
  30 movements across two pages, and each row had the expected source-document
  ID. Build and focused Inventory closure tests were rerun after this change;
  both builds had 0 warnings/errors and the unit group passed 6/6.
- `PurchasingSupplyLeavesPromiseUnknownAndPreservesSourceIdentity` passed 1/1
  on the first runtime. The PO's order date was not treated as a supplier
  promise; PO and line identities and remaining quantity remained intact.
- Real-stack Chromium Playwright passed 2/2 on the retry runtime: warehouse
  mode/location/traceability-field visibility, and receipt-date persistence
  plus one-line receipt, two-line receipt/issue and exact lost-response replay.
  The exact effects remained unchanged on replay. The automated interaction
  counts were 6 for one-line receipt, 12 for two-line receipt, and 10 for
  two-line issue; elapsed browser durations include API/catalog waits and are
  not human handling-time measurements. Captured screenshots 16–18 were
  opened and inspected under
  `artifacts/test-results/inv-closure-fast-retry-20261213/screenshots/`.
- Inventory CSV closure tests passed 6/6 after replacing an unnecessary
  10,001-row serializer fixture with 30 rows. The product has no new export
  row cap.
- INV-25 is PASS for the tested unknown promised-date rule. The branch-scope
  export, warehouse-mode/date, and existing traceability evidence only narrow
  T25/T26/T37/T44 and IN02/04/12/31/32; these requirements remain PARTIAL in
  the ledger where their complete oracles are not covered. Current tally:
  **69 PASS / 41 PARTIAL** of 110 engineering rows. Capacity deferrals, IN29
  and human IN35 retain their separate dispositions. Overall status remains
  `NOT_COMPLETE`.

## Earlier evidence snapshot — historical, 2026-12-13

## Latest final-source targeted evidence — 2026-12-13

Baseline `4ae3acd3fce96a90e47d2b5ae7f19fc88b388d10` matched `origin/dev`.
The 66 previous accepted rows and their evidence are preserved.

- Release builds: IntegrationTests and InventoryTests passed with 0 warnings/errors before the final adjustment/concurrency assertions; after those changes, InventoryTests passed again with 0 warnings/errors, and IntegrationTests was rebuilt successfully after the adjustment source change.
- Disposable PostgreSQL `inventory-transfer-conversion-20261213`: 339 migration scripts / 29 manifests + Development Seed; `TransferKeepsCatalogConversionSnapshotAfterLaterCatalogChange` passed 1/1. TRX `backend/Tests/Modules/Inventory/TestResults/inventory-transfer-conversion-20261213.trx`.
- Disposable PostgreSQL `inventory-uom-owner-final-20261213`: same migration/seed set; `PosCartAndInventoryIssuePreserveFactorTwelveConversion` and `T27PartialSalesFulfillmentAndReturnPreserveStockAndRemainingOrder` passed 2/2. TRX `backend/Tests/Integration/TestResults/inventory-44-uom-owner-final-20261213.trx`.
- POS oracle: 1 BOX × factor 12 reserves 12 base units; one source-linked sale issue stores entered 1/factor 12/base 12; the completed physical return restores one BOX with the same factor/base quantity and source sale-line identity. Sales T27 remained passing in the same final run.
- Group D scoped API read authorization: `BranchActorReadsOnlyWarehouseScopedInventoryAndVisibleWarehouseList` passed 1/1 on disposable `inventory-auth-read-matrix-20261213`, TRX run `6baeed67-94a9-459c-b3d2-1da12cfa4ce8`, after 339 ordered scripts/29 manifests + Development Seed. It verifies allowed branch-scoped balance/summary/history/warehouse reads and denies cross-branch history, valuation without permission and cross-entity balance reads. TRX `backend/Tests/Integration/TestResults/inventory-44-auth-read-matrix-20261213.trx`; tested file blob `5937a7a783aea76860e540eb7c4a04f22365db3e`. This is partial Group D evidence; detail/export/UI and remaining route cases are open.
- Group C adjustment acceptance passed in the final combined 2/2 PostgreSQL campaign `inventory-final-g-concurrency-20261213` (TRX run `322b2ff5-0151-4c03-948f-ccfcd94bfe02`): exact request replay returns the persisted ID/state, changed payload conflicts, queue states persist, cutoff denial has no effects, and posting/replay produces one movement with no repeated outbox effects. The source defect was corrected in `InventoryRepository.cs`; adjustment UI and audit-record inspection remain open. Tested blobs: repository `a496871562954709e296e200838c35debaf9540e`; test file `2f7ee991936ba50177deb2b31834bdc666b2f312`.
- Group G/T48 concurrent Inventory read/write oracle passed 1/1 in `inventory-final-g-concurrency-20261213`, TRX run `322b2ff5-0151-4c03-948f-ccfcd94bfe02`, after 339 scripts/29 manifests + Development Seed. Six issues overlapped twelve balance/summary/history reads; final stock was independently 14 from 20 less six, and subsequent reads added no operation/movement/outbox effects. POS/receipt contention and latency/lock measurement remain open. Test blob: `2f7ee991936ba50177deb2b31834bdc666b2f312`.
- Group H/T43 bounded gates: ArchitectureTests passed 23/23 (TRX run `8cbf6cf1-1cff-4c3c-9e14-41189f76b802`); disposable OpenAPI contract passed 1/1 (TRX run `544e2705-5e85-41d4-9ecb-8bc1cbb9af0e`); fresh-tenant Quality lifecycle API acceptance passed 1/1 (TRX run `2f3b8f4f-de92-49ad-97cd-0f062f9f7514`) for ReadOnly, Disabled and unentitled mutation denial. T43 is PASS for this bounded optional-module lifecycle/authorization absence oracle.
- Production correction: POS now reserves `CatalogQuantityConversion.BaseQuantity` and passes its resolved conversion factor through the owner capability. No public API, migrations, UI, seed, or pricing/cost formula changed.
- Scope status: INV-08 is PASS for frozen transfer conversion; T43 is PASS for its bounded lifecycle/authorization absence oracle. INV-18 remains PARTIAL due independent legacy-origin classification. Current count is 68 PASS / 42 PARTIAL of 110 engineering rows. No full POS/repository regression was run. Overall NOT_COMPLETE.

## Historical final acceptance evidence — 2026-12-13 (superseded)

Tested source: `c774051b2234ca4f6afdaa205c484c1222f011e3` (equal to origin/dev); no production source changes in this acceptance.

- Release builds: InventoryTests and IntegrationTests, PASS with 0 warnings/errors.
- Disposable runtime `inventory-final-accept-20261213`: 339 canonical ordered scripts / 29 manifests + Development Seed. Selected PostgreSQL Inventory acceptance passed 16/16; TRX `backend/Tests/Modules/Inventory/TestResults/inventory-final-acceptance-inventory-20261213.trx`. It covers receipt/issue/reserve/release exact quantities, changed-payload conflicts, opening batch recovery, lot/serial transitions, factor-12 UOM, count snapshots/scope/movement reconciliation/zero variance/scanning, held/damaged availability, quality hold/release, count approval/cutoff/policy races, and warehouse modes.
- The same-seed authorization selection after mutating Inventory tests produced 2/4; fixtures relying on seeded balance state failed (transfer expected OK/actual BadRequest; count expected position not found). Focused run on clean seed `inventory-auth-clean-20261213` passed 4/4, TRX `backend/Tests/Integration/TestResults/inventory-final-acceptance-authorization-clean-20261213.trx`. It covered transfer source/destination authorization and revocation, branch read scope, cost permission/redaction, and post reauthorization. The initial failures remain diagnostic, are not counted as passes, and do not establish a production defect.
- Runners completed cleanup; exact test-ID-owned containers/volumes were absent after completion. Shared development data/security settings were untouched.
- The full 112-row ledger now cites current overlap and preserves distinct gaps. The current disposition remains NOT_COMPLETE. Previously accepted T29/T31/T34, T27, T30/T33, Ledger rollback/RLS, D13/D14, broker, Sales/Collections, and 12/12 interaction evidence was retained without reruns.


## Current final remainder evidence — 2026-12-13

Baseline `4e408d24645bb21dba81b5c72b3cee29c3ea6fa3` matched `origin/dev`.
The 112 individual Closure Ledger rows were reconciled against existing
evidence before starting new runtimes; T45 duplicate transfer gaps were
removed without promoting adjacent requirements.

- Fresh runtime `inventory-close-rem-20261213` applied 339 ordered migration
  scripts from 29 manifests plus Development Seed. T29
  `T29 supplier return credit reconciles PO receipt, correction and Ledger once`
  passed 1/1; the fixture verifies partial PO receipts, one SupplierCredit,
  independent approved physical Quality return, exact quantity/lineage,
  replay/no duplicate credit and balanced exact-value journal. T34
  `T34 separate UOM quantities and fail closed on mixed currency without side effects`
  passed 1/1; EA/KG results stay separate and the foreign-currency receipt is
  rejected with zero persisted side effects. TRX files:
  `inventory-close-t29-20261213.trx` and
  `inventory-close-t34-20261213.trx` in
  `backend/Tests/Integration/TestResults/`.
- After the Service correction and final Release build, fresh runtime
  `inventory-close-final2-20261213` applied the same canonical migration/seed
  set. Service T31 passed 1/1 in
  `inventory-close-t31-service-final-retry-20261213.trx`: source/order,
  Catalog UOM/factor, quantities, valued issue/return, replay and unique
  operation/valuation assertions. Existing independent Manufacturing T30
  evidence supplies the other owner workflow required by T31.
- Ledger atomicity and security passed 11/11 in the same runtime. Tests prove
  rollback after injected accounting fact, journal, audit, outbox and source
  failures, forced RLS, no runtime bypass, and tenant/entity isolation. TRX:
  `backend/Tests/Modules/Ledger/TestResults/inventory-close-ledger-rollback-rls-final-20261213.trx`.
- The initial Service retest exposed an incorrect expected value: the fixture
  returned one of two issued units but asserted the total two-unit issue cost.
  The independently derived one-unit expected value was asserted; final T31
  passed. No product assertion or control was weakened.
- Release builds: IntegrationTests and LedgerTests succeeded with 0 warnings
  and 0 errors. Runtime runner completed and cleaned its exact owned container
  and temporary bind data. Existing broker, projection-rebuild, opening and
  transfer recovery evidence was reused. Historical-cost restatement is not
  supported under the frozen correction policy; immutable projection rebuild
  and approved current-state D14 correction are the applicable capabilities.
- Overall remains **NOT_COMPLETE**. Distinct open mandatory ledger rows and
  non-capacity IN33/IN34 work remain; million-scale and extended capacity are
  Product Owner-deferred, and IN35 is separate human operational acceptance.

## Final engineering closure evidence — current, 2026-12-13

### Latest owner-integration and reconciliation-display evidence

Baseline `14261f40968516b829f5f94d2ac11588236c91c3` matched `origin/dev`.
On one fresh disposable runtime, `inventory-final-rem-service-ui-verified-20261213`,
339 ordered scripts from 29 manifests and Development Seed were applied.
IntegrationTests Release build completed with 0 warnings/errors. Sequential
focused PostgreSQL results were POS lot/serial return 1/1, T27 partial Sales
fulfillment/physical return 1/1, T29 supplier credit 1/1, T30 Manufacturing
valued material return/output 1/1, QA12/QA14 return restriction/failure 2/2,
and Service cross-owner outcomes 1/1. TRX files are in
`backend/Tests/Integration/TestResults/` under the exact TestId-derived names.
The acceptance runner completed and removed its owned container and bind data.

Manufacturing material returns now receive cost/currency derived from persisted
Inventory issue valuation facts. T30 independently checks return quantity and
value, Inventory source lineage, WIP/output allocation, accounting facts and
journal rows, semantic account roles and amounts, and Inventory control
reconciliation. Ledger classifies this return as a COGS reversal. The T29
supplier-credit and QA control cases passed separately; T29 still lacks one
combined multi-line physical-return/SupplierCredit/Quality disposition oracle.
Service test outcome passed with a fixture selecting eligible stock in the
configured default location.

The valuation UI now distinguishes loading, unavailable, API error, matched
and actual discrepancy; no missing reconciliation result is presented as a
financial difference. The real-stack valuation state Playwright case passed
1/1. Frontend `pnpm run typecheck` passed, root `pnpm -w run
architecture:frontend` passed boundaries/fixtures/localization, and the focused
Inventory slice suite passed 13/13. Node emitted the known non-failing engine
version warning (project asks for 24.13.0; local runtime is 24.15.0).

Disposition remains NOT_COMPLETE. T31, T34, broader owner oracles, non-capacity
IN33 and remaining IN34 drills are still open; capacity deferral and human IN35
remain separate. The accepted Sales and Collections financial oracles and the
12/12 UI interaction matrix were preserved at their recorded run identities.

### Independent review corrections — latest bounded evidence

The prior reviewed correction started at `ed06aded970998cfe065b131177da5d671259222`.
Final T30 passed **1/1** on fresh disposable PostgreSQL TestId
`inventory-d14-t30-final2-20261213`; the runner applied 339 scripts from 29
manifests and Development Seed, then removed its owned container and storage.
TRX: `backend/Tests/Integration/TestResults/inventory-d14-t30-final2.trx`.
T33 and the D13 policy PostgreSQL oracle passed **2/2** on
`inventory-d13-d14-final3-20261213`. The separate earlier `inventory-final-closure-20261213d`
run below remains historical evidence and is not relabeled as the latest
corrected T30 result.

The latest T30 oracle proves: (1) two distinct production orders each allocate
their own independent authorized 25 EGP under one approved policy; the second
order continues using its frozen policy snapshot after a newer policy version
is approved; (2) a current-state correction dated earlier than an already
posted valuation is rejected; (3) pending/stale source corrections do not
block receipt reversal; (4) an already-posted source correction requires a
separately approved -1 EGP correction to compensate the +1 EGP source change
before reversal; and (5) original movement counts remain unchanged while
persisted quantity, carrying value, cost layers, correction events and Ledger
facts are asserted independently. The D14 and D13 workflows are present in the
existing valuation and Manufacturing costing workspaces. Their latest real
browser acceptance is recorded below. The broader Inventory mission remains
**NOT_COMPLETE**.

Source under test was the worktree based on `ef98adc5f721edc3c3331dd222c8941bb11f711b`; final commit SHA was pending at capture time. Fresh disposable runtime `inventory-final-closure-20261213d` applied **339 ordered migrations from 29 manifests** and canonical Development Seed with separate admin/runtime roles.

### D13/D14 real-browser workflow acceptance — current candidate

The delivery started from `ecc9e86fc7300fcbcffc8f5eabba44f3d38b4938`, which
matched `origin/dev`. Playwright campaign
`inventory-d13-d14-ui-final-20261213` passed **2/2** on one local disposable
PostgreSQL runtime with 339 ordered scripts, 29 manifests, canonical
Development Seed, API, Worker, Vite and one browser worker. The test command
was `node .\node_modules\@playwright\test\cli.js test tests/e2e/inventory-real-stack.spec.ts '--grep=D13|D14' --workers=1 --trace on`.

- D13: created an output allocation policy in the existing Manufacturing
  costing UI, then approved it as a distinct authorized actor. Persisted state
  showed `Approved`, one policy rule, and different creator/approver IDs.
- D14: established a 2-unit × 10 EGP receipt, created a +1.25 EGP correction
  in Inventory valuation, then independently approved and posted it. API and
  SQL checks independently found 21.25 EGP carrying value in base currency,
  unchanged physical quantity, one posted correction fact, one journal and
  two journal lines with 1.25 EGP debit and credit totals.
- Both views resolved the product name and SKU through the Catalog public
  contract. Inspected Arabic screenshots:
  `artifacts/test-results/inventory-d13-d14-ui-final-20261213/screenshots/d13-policy-draft-ar.png`,
  `d13-policy-approved-ar.png`, `d14-value-correction-pending-ar.png`, and
  `d14-value-correction-posted-ar.png`.
- The test exposed and drove three corrections: effective permission lookup in
  the D13 panel, missing D14 create/approve grants in the Development
  administrator seed, and Catalog-resolved product labels in D14 history.
  Fresh `pnpm run typecheck` passed; API and DbMigrator Debug builds passed
  with zero warnings/errors. This is focused evidence, not a rerun of the
  earlier 327/327 frontend suite or full repository release campaign.
- The prior UI interaction matrix remains **12/12**. Its automated durations
  are not human handling-time evidence. The Product Owner explicitly deferred
  million-scale workloads and extended capacity certification on 2026-12-13;
  those capacities are not claimed as passed. IN35 remains human approval.

| Gate | Result | Scope |
|---|---|---|
| Integrated D13/D14/T30/T33/T46 tests | PASS 4/4 | Exact `FullyQualifiedName` selection in `IntegrationTests.csproj`; includes policy PostgreSQL test. TRX `backend/Tests/Integration/TestResults/inventory-final-Integration.trx`. |
| Inventory tests | PASS 39/39 | Full `InventoryTests.csproj`, TRX `backend/Tests/Modules/Inventory/TestResults/inventory-final-Inventory.trx`. |
| Manufacturing tests | PASS 25/25 | Full `ManufacturingTests.csproj`, TRX `backend/Tests/Modules/Manufacturing/TestResults/inventory-final-Manufacturing.trx`. |
| Ledger D14 tests | PASS 4/4 | Filter `LedgerInventoryValueCorrectionIntegrationTests`, TRX `backend/Tests/Modules/Ledger/TestResults/inventory-final-LedgerD14.trx`. |
| Release builds | PASS, 0 warnings/errors | Inventory, Manufacturing, Ledger, DbMigrator, IntegrationTests and the three corresponding test projects. |
| Architecture | PASS 23/23 | Release ArchitectureTests. |
| API/repository gates | PASS | OpenAPI Inventory 65 paths (three D14 routes added), generated-client drift, API breaking-contract, 31 module manifests, 8 DB-policy bootstrap scripts, 342 SQL migration-policy files, frontend boundaries/fixtures/localization, 73 release controls. |

The tests prove synthetic, policy-configured D13 allocation (fixed value,
percentage, residual, partial output, later cost, and Loss retained in WIP) and
D14 append-only value corrections for FIFO/Moving Average, posting-date
effective time, period/currency/approval controls, source lineage, exact layer
reconciliation, and no quantity movement. The migration upgrade test executes
the repository's forward SQL migration against a disposable transaction and
rolls its simulation back. T30/T33 assert owner facts and nonempty Ledger
journals with exact amounts. No real company policy approval is inferred;
source-consumed value remains explicitly unapplied and historical journal or
movement rewrite is unsupported.

The disposable runner reported completion and removed its owned container and
bind directory; no matching container or volume remained. The enclosing
PowerShell wrapper returned exit status 1 after all four test summaries showed
PASS and without a runner test/cleanup exception. This is an orchestration exit
status anomaly, not recorded as a clean wrapper exit. Node 24.15.0 emitted a
non-failing pnpm engine warning because package.json asks for 24.13.0.


### Final continuation tests before checkpoint freeze

- Frontend TypeScript typecheck passed after the warehouse table and localization
  changes. `pnpm run architecture:frontend` passed module-boundary fixtures and
  localization parity.
- Real-stack warehouse policy journeys passed **2/2**, one per fresh disposable
  PostgreSQL + Development Seed runtime, 339 ordered scripts/29 manifests:
  `inventory-final-in26-browser-20261213` verified putaway disabled→enabled
  suggestion→disabled suggestion; `inventory-final-in27-browser-retry-20261213`
  verified picking default-off→exact enabled suggestion→disabled, then direct
  issue and persisted 2 remaining units from 3. The IN27 Arabic screen was
  inspected at `artifacts/inventory-implementation-20261208/screenshots/22-warehouse-picking-enabled-ar.png`.
- Current-source real Worker broker recovery passed **1/1** on disposable
  `inventory-final-in34-worker-20261213` with an ephemeral authenticated
  RabbitMQ container using tmpfs. The existing acceptance forced a real
  Inventory StockIssued message through unacknowledged channel close and broker
  redelivery, then verified one Inbox/Projects fact and unchanged Inventory
  movement, valuation, Ledger fact and journal totals. TRX:
  `backend/Tests/Integration/TestResults/inventory-final-in34-worker-recovery-20261213.trx`.
  The PostgreSQL and broker containers were removed, owned bind storage was
  deleted, and Docker volume count remained 71.
- These focused tests close only their exact warehouse-policy and broker
  recovery oracles. They do not close the remaining mandatory ledger rows,
  complete IN33/IN34, or establish human IN35 approval.
This campaign does not close the full ledger: broader owner/security/recovery
rows, remaining IN33 workloads, remaining IN34 drills, applicable final
Sales/Collections verification, final source-SHA binding and human IN35 remain
separate. Engineering status remains **NOT_COMPLETE**.

### Final integrated regressions added 2026-12-13

- Ledger full suite: **60/60 PASS** on fresh disposable PostgreSQL + Development
  Seed, `inventory-final-ledger-rabbit-20261213`; 339 ordered migrations across
  29 manifests. Includes the real Worker RabbitMQ broker-recovery case. TRX:
  `backend/Tests/Modules/Ledger/TestResults/inventory-final-ledger-full-verified.trx`.
  The temporary RabbitMQ test broker used authenticated credentials and
  ephemeral `tmpfs`; cleanup confirmed no container or persistent storage.
- Analysis suite: **46/46 PASS** on `inventory-final-analysis-20261213`; includes
  PostgreSQL integration coverage and Sales analyzer exact assertion **2,200
  EGP**. TRX:
  `backend/Tests/Modules/Analysis/TestResults/inventory-final-analysis-20261213.trx`.
- Collections real-stack browser/API: **1/1 PASS** on
  `inventory-final-collections-e2e-20261213` with Development Seed, migrated
  PostgreSQL, API, AnalysisWorker and Vite. Exact metrics asserted:
  **622,815 EGP** gross open/due/overdue debit, **30,550 EGP** open credit,
  **592,265 EGP** signed net open/due. The populated result showed 35
  recommendations and 39 evidence items. Arabic/English/mobile screenshots
  were opened and visually inspected; paths are in the current status block.
- The RabbitMQ test harness first used an invalid environment variable and
  produced a 59/60 result; that attempt is superseded. After correcting broker
  startup readiness and credentials, the full run passed 60/60. No production
  code change was needed for that test failure.
- QA-27 expired-lot disposition passed **2/2** on fresh seeded disposable
  PostgreSQL `inventory-final-qa27-20261213`: ordinary issue remained blocked;
  authorized and approved scrap removed exactly two units with one immutable
  operation/movement; replay did not duplicate effects; Quality restriction
  was released. TRX:
  `backend/Tests/Integration/TestResults/inventory-final-qa27-20261213.trx`.
  This closes T13's expired-scrap oracle, while IN13's broader lot mutation and
  lineage matrix remains open.
- These results close T42's named financial regression oracle only. The
  remaining mandatory Inventory owner, IN33/IN34 and row-specific gates remain
  open; IN29 and IN35 retain their separate decisions.
- IN34 disposable projection-mismatch drill passed **1/1** on fresh
  migrated/seeded PostgreSQL `inventory-final-in34-projection-20261213`
  (339 scripts/29 manifests). The selected `InventoryBalanceRebuilderAcceptanceTests`
  test repaired stale and missing projections, preserved reservations, failed
  closed for an unsafe invocation and left no further changes on idempotent
  replay. TRX:
  `backend/Tests/Integration/TestResults/inventory-in34-projection-20261213.trx`.
  Valuation-mismatch, stuck-transfer and remaining incident drills are still
  open; this is not IN34 completion.
- T29 supplier-return financial oracle passed **1/1** on fresh migrated/seeded
  PostgreSQL `inventory-final-t29-return-20261213` (339 scripts/29 manifests).
  It asserted split receipt quantity, invoice and SupplierCredit adjustments,
  balanced nonempty VendorCreditNote journal, return lineage and exact replay
  without duplicate effects. TRX:
  `backend/Tests/Integration/TestResults/inventory-final-t29-return-20261213.trx`.
  Combined multi-line physical-return and Quality disposition acceptance is
  still open.
- D14 real API publication and authorization acceptance passed **1/1** on
  fresh migrated/seeded PostgreSQL `inventory-final-d14-api-20261213`
  (339 scripts/29 manifests). Unprivileged create and creator self-approval
  were denied, separate approval posted one Ledger fact, exact replay reused
  the correction, changed payload conflicted, and Inventory retained one +2
  receipt movement with no correction quantity movement. TRX:
  `backend/Tests/Integration/TestResults/inventory-final-d14-api-20261213.trx`.
  The failed first attempt was a test-only row-count expectation error and is
  superseded by the corrected 1/1 run; no production change was made.
- The D14 API financial assertion was strengthened and passed **1/1** on fresh
  migrated/seeded PostgreSQL `inventory-final-d14-value-reconcile-20261213`
  (339 scripts/29 manifests). Independent SQL reads prove Inventory carrying
  value increased exactly **20 EGP** for the 2 × 10 EGP receipt, then exactly
  **1 EGP** for the approved value correction (net +21 EGP), while the receipt
  movement remained the only physical quantity movement and one Ledger fact
  posted. TRX:
  `backend/Tests/Integration/TestResults/inventory-final-d14-valuation-reconcile-20261213.trx`.
- The full current Inventory authorization API class passed **5/5** on fresh
  seeded PostgreSQL `inventory-final-auth-class-20261213` (339 scripts/29
  manifests), including branch reads, valued receipt, D14 independent approval,
  transfer revocation/recovery and count posting permission revalidation. TRX:
  `backend/Tests/Integration/TestResults/inventory-final-auth-class-20261213.trx`.
  This does not replace remaining browser or disclosure/tenant/entity matrices.
- D14 list/detail authorization follow-up passed **1/1** on fresh migrated and
  seeded PostgreSQL `inventory-final-d14-read-auth-retry-20261213` (339
  scripts/29 manifests). The correction creator and an unprivileged actor were
  denied list/detail access; the separate approver read the pending correction
  and its requested value. TRX:
  `backend/Tests/Integration/TestResults/inventory-final-d14-read-auth-retry-20261213.trx`.
  The initial run failed due to an incorrect test JSON property name; the
  contract and DTO identify the field as `requestedSignedValueDelta`, and the
  corrected fresh-runtime run passed. No production change resulted from the
  failed attempt. Export and broad cost-disclosure coverage remain open.
- T11 damage and shortage custody now have end-to-end bounded proof. The
  PostgreSQL Inventory test passed **1/1** on fresh seeded runtime
  `inventory-final-t11-damage-20261213`. One received unit was posted to
  destination status `Damaged`, 3 units remained `InTransit`, then the remaining
  3 were received as `Available`; total quantity was conserved. Over-receipt
  had no effects, exact replay remained stable, and same-key replay with
  changed destination status conflicted. TRX:
  `backend/Tests/Modules/Inventory/TestResults/inventory-t11-damage-receipt-20261213.trx`.
  The real browser multi-line transfer passed **1/1** on fresh seeded
  `inventory-final-t11-browser-copy-20261213`; keyboard toggling of the Arabic
  damaged-condition checkbox submitted `destinationStatus=Damaged`; API balance
  assertions confirmed Available unchanged, Damaged +0.25 and InTransit 1.75.
  Screenshots `artifacts/inventory-implementation-20261208/screenshots/21-transfer-damaged-receipt-ar.png`
  (dialog state) and `12-transfer-multi-line-partial-ar.png` (persisted partial
  transfer list) were opened and visually inspected. The control only records
  damaged custody; it does not claim a downstream Quality disposition was
  created. API/AnalysisWorker Debug builds completed with zero warnings/errors;
  frontend typecheck, localization verification, architecture fixtures and
  OpenAPI validation passed after the change.

## Automated interaction measurements — bounded recovery, 2026-12-12

The bounded transfer dialog and UI-measurement assignment is recorded separately from the suspended broad Inventory mission. Stable dynamic transfer lines from the existing two-line minimum through the backend 100-line cap use the current document contract. The real browser transfer regression passed 1/1, covering add/remove, committed shipment, and partial receipt.

Receipt 1 and 20 PASS rows remain from `inventory-measurement-final-20261212`. The other nine prior PASS rows and transfer regression remain from `inventory-measurement-continuation-20261212`; the matrix's 12 cases span three disposable runtime initializations in total. Only the missing Transfer-1 row was executed in the focused follow-up `inventory-transfer-one-20261212`, which applied 337 ordered migrations + Development Seed, started one API/Vite/AnalysisWorker stack, and used one Chromium worker. The former Transfer-1 interruption is superseded by this result; none of the other eleven cases was rerun.

The focused Playwright invocation used `--grep 'measures the real UI interaction matrix' --workers=1 --reporter=line --trace on`, with a 120-second test cap, 15-second navigation cap, 8-second action cap and 20-second response cap. Step diagnostics show all workflow actions passed using accessible names for both warehouse comboboxes. Transfer-1 measured 1 line, 8 UI interactions, zero repeated shared fields, one confirmation, 4,629 ms browser elapsed, 361 ms create response and 263 ms shipment response. Persisted document `01a26b89-6b9f-7227-b224-a455668322dd` is `Received` with requested/shipped/received quantities 1/1/1; independent balance reads verified source 10→9 and destination 0→1. Run JSON, Playwright output/trace, service stdout/stderr and process status are in `artifacts/test-results/inventory-transfer-one-20261212/`. Disposable container and bind storage cleanup succeeded.

Successful matrix rows (lines, UI interactions, repeated shared fields, physical confirmation, browser elapsed, API duration, persisted quantity/custody):

| Case | Measured result |
|---|---|
| Receipt 1 | 1; 6; 0; 1; 3,778 ms; 482 ms; 1 movement, +1 base qty. |
| Receipt 20 | 20; 82; 0; 1; 24,152 ms; 1,139 ms; 20 movements, +20 base qty. |
| Receipt 100 | 100; 402; 0; 1; 275,315 ms; 3,823 ms; 100 movements, +100 base qty. |
| Issue 1 | 1; 6; 0; 1; 3,685 ms; 463 ms; 1 movement, −1 base qty. |
| Issue 20 | 20; 82; 0; 1; 24,690 ms; 975 ms; 20 movements, −20 base qty. |
| Issue 100 | 100; 402; 0; 1; 290,920 ms; 3,902 ms; 100 movements, −100 base qty. |
| Transfer 1 | 1; 8; 0; 1 instant transfer; 4,629 ms; create 361 ms / shipment 263 ms; `Received`, requested/shipped/received 1/1/1; source 10→9, destination 0→1. |
| Transfer 20 | 20; 102; 0; 1 shipment; 23,193 ms; create 674 ms / ship 1,866 ms; 20 shipped, 0 received, Shipped. |
| Transfer 100 | 100; 502; 0; 1 shipment; 272,082 ms; create 2,195 ms / ship 8,395 ms; 100 shipped, 0 received, Shipped. |
| Count 1 | 1; 6; 0; 0 postings; 2,084 ms; one save 266 ms; 1/1 durably entered, total 1, not posted. |
| Count 20 | 20; 25; 0; 0 postings; 3,476 ms; one save 305 ms; 20/20 durably entered, total 20, not posted. |
| Count 100 | 100; 107; 0; 0 postings; 13,382 ms; two saves 485/692 ms; 100/100 durably entered, total 100, not posted. |

All repeated shared-document fields were zero. Count records are durable entry measurements, not final posting. Transfer 20/100 measure shipment only, leaving quantities in transit; receiving is separate. Transfer 1 uses the instant workflow and its one confirmation persisted `Received` plus exact source/destination quantity deltas; it does not represent separate dispatch and receipt actions. Automated timings/actions do not represent human handling time. Receipt/issue seed SKU is non-valuated, and zero valuation rows in these measurements are not valuation acceptance. Persisted quantity/count/transfer assertions are identified by source document/session in the test. API/Vite/Worker output and process exit events are in each local run artifact directory; the new focused trace is retained under `frontend/test-results/`. Each disposable runner cleaned its exact container and bind storage; no shared database or volume was touched.

`pnpm run typecheck` passed after the source/test changes. The automated UI matrix is now 12/12 measured; the bounded measurement request is complete. Human handling time is separate, and the suspended broader Inventory mission remains **NOT COMPLETE**. D13/D14, remaining mandatory Closure Ledger requirements, IN33/IN34 work beyond current bounded evidence, and human IN35 remain open.
## Current financial-correctness continuation — 2026-12-11

This is the authoritative post-change evidence for source commit
`d60f8914f0dd69b298841d9844e9096670a93483`; older sections remain historical.
All runs were local against disposable PostgreSQL on the existing Docker
container; no shared volume, credential, RLS policy, production environment or
GitHub workflow was changed.

- Manufacturing partial-output valuation now allocates only the currently
  unallocated Good-output WIP across the remaining ordered quantity. This
  prevents the cumulative-cost/current-report-quantity error and fails closed
  if committed output already exceeds approved cost. Additional cost between
  reports is included in the remaining-cost basis. The Manufacturing variance
  fallback now uses the configured legal-entity base currency instead of
  hardcoded EGP.
- Fresh runtime `todir_inventory_owner_20261211c`: canonical migration and
  Development Seed completed **328/328**; T30 passed **1/1**, T33 passed
  **1/1**, and T46/IN33 passed **1/1** after the final source build. T30
  persisted Good output values **15 + 10 = 25 EGP** for 6 + 4 units. Owner
  inspection found four Posted Inventory Ledger facts (receipt, issue, and two
  output receipts), each with a non-empty two-line balanced journal.
- Fresh runtime `todir_inventory_closure_20261211d`: canonical migration and
  seed completed **328/328** and the complete Inventory suite passed
  **29/29** with the `erp_app` runtime role. A contaminated rerun on the
  T33-mutated database produced `inventory.period_locked` in 16 cases and is
  retained as a non-acceptance diagnostic; the fresh run is authoritative.
- Manufacturing unit regression passed **16/16**. The authoritative status
  remains `NOT_COMPLETE`; IN33, IN34, browser authorization/recovery, the
  remaining owner matrix and IN35 human operational approval are still open.

## Current continuation evidence — 2026-12-10

The current evidence is bound to source commit
`4c470662cac43fc15de3c8b64a02bdf64900e5bc` and supersedes earlier current-scope claims
where they conflict. All execution was local against disposable PostgreSQL;
the shared database volume and production environments were not modified.

- `todir_inventory_acceptance_20261210x`: canonical 328-script migration/seed;
  `InventoryPostgresIntegrationTests` **22/22** with `erp_app`. This includes
  independent transfer stock setup, multi-line custody/replay, scanner replay,
  location scope, 1,000-position count, blind controls, and persisted
  `count_line.posted_operation_id` lineage.
- `todir_inventory_acceptance_20261210z`: real API + PostgreSQL + Vite
  preview + Chromium acceptance **9/9 in 34.8 seconds**, one worker. The
  browser journeys cover populated workspaces, English mobile navigation,
  instant transfer, multi-line shipment/partial receipt, inline and scoped
  counting, blind-data redaction, independent approval/posting, and lost-
  response barcode replay without double counting.
- Inspected fresh screenshots: `07-overview-mobile-en.png`,
  `12-transfer-multi-line-partial-ar.png`, and
  `13-count-blind-approved-posted-ar.png`.
- API Release build PASS (the running governed API retained port 5080 and the
  build used `DisableApiPortCleanup=true`); Architecture **23/23**. The
  frontend E2E file itself executed successfully; a separate post-change
  TypeScript typecheck retry was limited by host commit memory and is not
  reported as a new PASS.

The authoritative disposition remains `NOT_COMPLETE`. These results close
only the verified bounded continuation; they do not close all INV-01–28,
T01–T48 or IN00–IN35 requirements.

## Historical financial/performance closure — 2026-12-10

This section is bound to tested source commit
`4c470662cac43fc15de3c8b64a02bdf64900e5bc` and supersedes the older source
identifiers above for the rows it covers.

- T30: `dotnet test backend/Tests/Integration/IntegrationTests.csproj -c
  Release --no-build --nologo --filter
  'FullyQualifiedName~InventoryOwnerFinancialAcceptanceTests.T30Integrated'`
  passed **1/1** on fresh disposable `todir_inventory_owner_20261210au`.
  The fixture created a valued Purchasing order under the configured Planning
  budget policy, approved it, received one component at 25 EGP through the
  Purchasing owner contract, consumed it in Manufacturing, reported one KG of
  output, and asserted immutable Inventory valuation, Manufacturing material
  cost/output commitment, and balanced Ledger source facts. The seed/migration
  run applied **328/328** scripts with separate `postgres` setup and `erp_app`
  runtime credentials.
- T33: the same focused command with `T33CrossPeriod` passed **1/1** on fresh
  `todir_inventory_owner_20261210at`. The fixture closed the 2026 source
  period, rejected an in-period Inventory reversal, created an open 2031
  period through the Ledger owner, and accepted the cross-period Inventory
  reversal with signed movement/value compensation and zero Ledger imbalance.
- T46/IN33 bounded measurement: the focused `T46In33` command passed **1/1**
  on `todir_inventory_owner_20261210ap`, using the runtime role and real
  `InventoryRepository.ReceiveBatchAsync`. One run measured 1/20/100/500-line
  batches at **495.6 / 1,626.4 / 6,192.5 / 28,409.3 ms**, followed by eight
  concurrent hot-product commands with eight distinct committed operation
  identities. `EXPLAIN (ANALYZE, BUFFERS)` returned a bounded backward index
  scan with 0.096 ms execution time for the stock-history page. This is a
  conservative local operating-envelope measurement, not production capacity;
  IN33 remains open because the prescribed million-scale, broker-outage,
  rollback and full p50/p95/p99/user-effort matrix was not completed.
- IN34: the governed disposable recovery command
  `dotnet run --project backend/DbMigrator/DbMigrator.csproj -c Release
  --no-restore -- --rebuild-inventory-balances
  c9fea3c8-249d-f150-a53a-84f5a891c82b
  aad8a34b-344c-9e5b-8d58-57f182fc6528` completed on
  `todir_inventory_owner_20261210ap` with **changed rows: 0** after migration
  verification. No stock or movement rows were edited manually. IN34 remains
  PARTIAL because the complete incident drill matrix is still open.
- Final affected Inventory regression after the T30/T33 source changes:
  `dotnet test backend/Tests/Modules/Inventory/InventoryTests.csproj -c Release
  --no-restore --nologo --logger 'console;verbosity=minimal'` passed **29/29**
  on fresh `todir_inventory_owner_20261210av` with `erp_app`.
- Failed disposable attempts are not acceptance evidence: the first valued T30
  attempt was rejected by the real Planning budget-control contract, and a
  reused T33 database correctly rejected a second reversal after the original
  had already been closed/reversed. Both were corrected by using the governed
  bucket/approval fixture and fresh databases.

## Evidence identity

- Starting SHA: `19b6db52769bb1a392632315ea55eac8fbe1ee1e`.
- Verified implementation source SHA: `2c834d66543c754edc52975883a55e2eef6e434b`.
- Final documentation delivery commit is recorded in the final delivery report; it contains no production-code changes beyond this verified implementation source.
- Verification date: 2026-12-08, Africa/Cairo.
- Execution mode: local Windows machine only.
- Database: disposable PostgreSQL database `todir_inventory_impl_20261208`; shared volumes were not reset.
- Latest runtime database: disposable PostgreSQL database `todir_quality_acceptance_vertical_20261208`; canonical migration and development seed completed with 324 ordered scripts and the seeded traceability lot.
- Runtime roles: PostgreSQL admin was used only for disposable setup/seed tests; application tests used the non-superuser runtime role with RLS.
- Browser evidence: `artifacts/inventory-implementation-20261208/screenshots/`.

## Commands and results

| Gate | Command/result |
|---|---|
| API Release build | `dotnet build backend/Api/Api.csproj -c Release --no-restore` — PASS |
| Inventory PostgreSQL | `dotnet test backend/Tests/Modules/Inventory/InventoryTests.csproj -c Release --no-build --logger console;verbosity=minimal` with fresh `todir_inventory_final_20261209b` — 17 passed, 0 failed |
| API composition | `dotnet test backend/Tests/Integration/IntegrationTests.csproj -c Release --no-restore --filter FullyQualifiedName~ApiCompositionTests` with the disposable runtime database and seed credentials — 5 passed, 0 failed |
| Ledger owner regression | `dotnet test backend/Tests/Modules/Ledger/LedgerTests.csproj -c Release --no-restore` — 56 passed, 0 failed |
| Catalog owner regression | `dotnet test backend/Tests/Modules/Catalog/CatalogTests.csproj -c Release --no-restore` — 18 passed, 0 failed |
| FinanceBase owner regression | `dotnet test backend/Tests/Modules/FinanceBase/FinanceBaseTests.csproj -c Release --no-restore` — 35 passed, 0 failed |
| Architecture | `dotnet test backend/Tests/Architecture/ArchitectureTests.csproj -c Release --no-restore` — 23 passed, 0 failed |
| Seed/migration | `dotnet test backend/Tests/SeedData/SeedDataTests.csproj -c Release --no-restore` — 9 passed, 0 failed; latest fresh/upgrade DbMigrator verification 324 scripts |
| Frontend TypeScript | `pnpm run typecheck` — PASS |
| Frontend architecture/localization | `pnpm run architecture:frontend` — PASS |
| API drift | `pnpm run api:drift` — PASS; 64 API paths |
| Frontend unit suite | `pnpm run test:frontend` — 321 passed, 0 failed |
| Frontend Release build | `pnpm --dir frontend build` — PASS; existing chunk-size warnings only |
| Real browser | `pnpm --dir frontend test:e2e tests/e2e/inventory-real-stack.spec.ts` — 2 passed in 31.1s on isolated PostgreSQL runtime; fresh screenshots inspected |

The latest Purchasing recovery/policy closure was verified after source commit `ea2c8829` on local PostgreSQL 18, host port `15433`:

- Migration compatibility: `inventory-schema.sql` working blob equals `git rev-parse 2b9cd298:backend/DbMigrator/Database/bootstrap/inventory-schema.sql` (`e1789fc7edfb4c0a8914ea2b986dd717518ea791`). The previously applied intermediate checksum `d8086b4387a76aed8697fc8179866024e8792a8f177e37729ccf123d354c98db` was normalized only for the exact `(inventory, inventory-schema.sql)` identity; the canonical checksum recorded afterward was `027542a14f92232efa2ad23c9840340d88747d606899b88c7be2ef8de6244d01` and `applied_at` was preserved. Unknown checksum changes still fail closed.
- Fresh install: disposable `todir_inventory_policy_fresh_20261208` applied `purchasing-schema.sql`, both over-receipt forward fixes, and all 324 ordered scripts from 29 manifests. Upgrade: `todir_transfer_acceptance_20261208` applied both forward fixes without rewriting the baseline migration identity; both databases retained `purchase_order_line_cancelled_and_closed_limit_check` and no received-quantity upper-bound constraint.
- `dotnet test backend/Tests/Integration/IntegrationTests.csproj -c Release --no-build --filter "FullyQualifiedName~QualityBackendAcceptanceTests"` with local RabbitMQ `/erp-dev` credentials — **30 passed, 0 failed**. The first run without RabbitMQ credentials was 29/30 and failed only with broker `ACCESS_REFUSED`; it was not treated as acceptance evidence.
- `QA-11c` — **PASS**: a wrapper forced a stale Purchasing version after Inventory committed; the original payload hash was retained, exact replay returned the same receipt IDs, changed quantity returned `purchasing.idempotency_conflict`, and Inventory operation/valuation/link counts stayed unchanged.
- `QA-11d` — **PASS**: Tolerance admission validated within the configured 5% limit; a 6% overage returned `purchasing.over_receipt_not_allowed` with zero Inventory operations; Approval returned `purchasing.over_receipt_approval_required` before Inventory.
- Focused post-change gates: QA-11b/QA-11c/QA-11d + QA-12 **2/2 selected run**, Inventory PostgreSQL **16/16**, Purchasing module **10/10**, API Release build **PASS**, DbMigrator Release build **PASS**, Architecture **23/23**. The full Quality rerun is the authoritative 30/30 result above.

## Latest continuation evidence

- Same-warehouse transfer validation was exercised by `SameWarehouseDistinctLocationsAreValidTransferPositions`: distinct locations are accepted and identical source/destination locations are rejected.
- The transfer dialog now opens with blank product/warehouse/quantity/UOM choices, Catalog-owned UOMs, explicit location choices where applicable, visible operational/posting dates, one stable idempotency key per dialog intent, and a stable source document identity.
- `dotnet build backend/DbMigrator/DbMigrator.csproj -c Release --no-restore` passed after adding the canonical zero-balance `LOT-SEED-001` traceability fixture. The existing stock oracle is unchanged.
- `pnpm --dir frontend build` and `pnpm run typecheck` passed after the transfer retry and public-boundary corrections.
- The latest backend/API verification also passed `Purchasing` Release build, API composition 5/5, and Architecture 23/23 after the bounded balance-page and transactional receipt changes.
- The transactional Purchasing receipt regression proves invalid multi-line batches roll back, valid two-line batches commit once, exact replay returns the same operation identities, and return intake persists the `Return` operation purpose. This does not replace the remaining owner-module financial and custody fixtures.
- The bounded balance page uses a stable identity cursor and limit+1 continuation; the read-path regression proves page continuation without duplicate positions and without read-side expiry/outbox writes.
- Receive, issue, status-change, and opening forms expose Catalog-owned UOM selection and explicit blank warehouse/UOM options. Transfer receipt retries preserve idempotency for unchanged payloads and expose posting-date validation.

The first Catalog and SeedData attempts intentionally failed because the test-specific local connection variables were absent. They were not source failures; reruns with the approved disposable admin/runtime connections passed completely. No credentials are included in this evidence.

## Real-stack browser evidence

The Playwright test used real authentication, real API responses, real PostgreSQL data, and no `page.route` financial/auth mocks.

- [Arabic overview](../../artifacts/inventory-implementation-20261208/screenshots/01-overview-ar.png): server aggregate KPIs and populated balance table.
- [Arabic balances](../../artifacts/inventory-implementation-20261208/screenshots/02-balances-ar.png): bounded authoritative balance details.
- [Arabic locator](../../artifacts/inventory-implementation-20261208/screenshots/03-locator-ar.png): real locator workspace.
- [Arabic transfer form](../../artifacts/inventory-implementation-20261208/screenshots/04-transfer-modal-ar.png): blank, source-driven transfer form with explicit dates and no arbitrary warehouse/quantity/UOM defaults.
- [Arabic transfers](../../artifacts/inventory-implementation-20261208/screenshots/04-transfers-ar.png): truthful empty state because no transfer record exists in the fixture.
- [Arabic traceability](../../artifacts/inventory-implementation-20261208/screenshots/05-traceability-ar.png): real lot rows with Catalog-resolved product labels/SKUs and actual dates/statuses.
- [Arabic mobile receive](../../artifacts/inventory-implementation-20261208/screenshots/06-receive-mobile-ar.png): required fields are blank/explicit; no invented quantity, warehouse, UOM, source, or currency.
- [English mobile](../../artifacts/inventory-implementation-20261208/screenshots/07-overview-mobile-en.png): English navigation and no document-width overflow.

The screenshots were regenerated after the last frontend correction and visually inspected. The real test asserts populated overview rows, populated traceability rows, truthful transfer empty state, mobile dialog visibility, English navigation, Arabic navigation absence in English mode, and `scrollWidth <= innerWidth + 1`.

## Finding disposition

| Finding | Disposition in this delivery | Evidence |
|---|---|---|
| INV-01 | Corrected; real lots/serials API and browser traceability rows | `ListLotsAsync`, `ListSerialsAsync`, Playwright traceability assertion |
| INV-02 | Corrected for fabricated values; detail lineage still needs full mutation fixture | detail modal source review + browser traceability |
| INV-03 | Backend Instant/InTransit dispatch and partial/final receipt mutation is proven; browser transition, multi-line custody, and authorization lifecycle remain open | `InstantAndInTransitTransfersConserveStockAndAreReplaySafe`, Inventory 17/17 |
| INV-04 | Corrected demo/local lifecycle; full owner-linked reservation lifecycle remains open | bounded reservations API + Inventory 16/16 |
| INV-05 | Corrected demo/local lifecycle; approval/posting separation needs independent matrix | bounded adjustment API + Inventory 16/16 |
| INV-06 | Corrected fake opening list; full posting evidence remains open | movement-history-backed opening tab |
| INV-07 | Corrected UI fallback identity and Catalog lookup; alternate-UOM authorization fixture open | frontend typecheck/build + Inventory/Catalog suites |
| INV-08 | Visible Catalog-owned UOM selection added to affected forms; frozen conversion end-to-end owner fixture remains open | Catalog 18/18; Inventory 16/16; no complete owner fixture |
| INV-09 | Corrected constant source identity in manual reservation form; source-linked lifecycle open | code review + typecheck |
| INV-10 | Removed hardcoded SAR/quantity defaults; cost-owner and non-valuated owner fixtures open | code review + browser form evidence |
| INV-11 | Purchasing receipt admission is serialized for the covered PO contract; broader cross-owner lost-response/conflict matrix remains open | QA-11e concurrent race, Inventory 17/17 |
| INV-12 | Corrected and reproduced by PostgreSQL test | `PhysicalCountSnapshotCreatesUniqueLinesForEveryBalance`, Inventory 16/16 |
| INV-13 | Not fully closed; transfer identity/position edge matrix open | repository path exists; no complete executable oracle |
| INV-14 | Not fully closed; branch/warehouse transition authorization and revocation open | existing guards preserved; no complete API matrix |
| INV-15 | Corrected summary/detail split and added stable-cursor bounded balance page; >500-position last-row fixture remains open | `GetBalanceSummaryAsync`, `GetBalancesPageAsync`, Inventory 16/16 |
| INV-16 | Corrected read-side mutation; worker expiry exact-once fixture open | `ReadPathsDoNotExpireReservationsOrWriteOutbox`, Inventory 16/16 |
| INV-17 | Partially corrected with bounded owner lists and atomic multi-line receipt contract; complete multi-variant owner fixture remains open | bounded page/receipt tests; no complete owner fixture |
| INV-18 | Not fully closed; Sales/POS alternate-UOM source identity fixture open | existing contracts preserved |
| INV-19 | Not fully closed; valued Purchasing/Manufacturing source-owner fixture open | FinanceBase 35/35; no complete owner fixture |
| INV-20 | Return intake now persists explicit `Return` purpose; complete correction/lineage owner fixture remains open | Inventory 16/16 targeted regression |
| INV-21 | Not fully closed; count approval/cutoff separation matrix open | existing policy paths preserved |
| INV-22 | Not fully closed; blind/batch/large-count workflow open | real count collision correction only |
| INV-23 | Not fully closed; authorized disposition path open | expiry guard preserved; no global relaxation |
| INV-24 | Corrected fail-closed mixed-currency aggregation; complete ledger/date reconciliation open | Inventory 16/16 + FinanceBase 35/35 |
| INV-25 | Not fully closed; owner promised-date fixture open | no fabricated date added |
| INV-26 | Corrected arbitrary form defaults and exposed explicit Catalog UOM choices; current frontend compilation is verified | typecheck, frontend architecture, localization, API drift, unit suite 321/321, Release build |
| INV-27 | Real-stack test remains partial: latest mobile/English run passed, desktop rerun was unstable; historical 2/2 is superseded | latest local Playwright evidence |
| INV-28 | Partially closed; full cost redaction/revocation/warehouse scope matrix open | architecture 23/23 and existing guards; no blanket claim |

## T01–T48 oracle reconciliation

The older grouped disposition snapshot was superseded and removed because it
contradicted later exact-run evidence (including T22–T24, T27–T33, T39–T46).
The individual T01–T48 rows in
[`INVENTORY_OPERATIONAL_EXCELLENCE_CLOSURE_LEDGER.md`](INVENTORY_OPERATIONAL_EXCELLENCE_CLOSURE_LEDGER.md)
are authoritative and preserve each run identity, exact scope, remaining gap,
and bounded disposition. The pre-runtime reconciliation did not upgrade any
row merely because related tests existed.

## IN00–IN35 and performance boundary

The canonical IN00–IN35 requirements remain applicable. This delivery proves the corrected count identity, bounded read surfaces, server aggregate, read/write separation, Catalog identity, local real-stack screens, RLS-backed owner suites, and migration/lease gates. It does not claim IN00–IN35 completion for unexecuted cross-module workflows, large populations, authorization transitions, or performance.

No mutation p50/p95/p99 baseline, 1/20/100-line effort study, 1,000+ count run, >500-position fixture, or millions-scale IN33 envelope was executed here. Therefore no production capacity or performance certification is claimed.

## Preserved financial and external boundaries

- Existing Sales 2,200 EGP and Collections `622,815 debit / 30,550 credit / 592,265 signed net` oracles remain unchanged and are not recalculated from Inventory UI data.
- Existing Ledger worker recovery is green at 56/56 with the real local broker credentials and no duplicate journal/outbox rows in the acceptance test.
- No new financial formula, tax policy, or owner-module posting behavior was invented.
- No GitHub Actions, cloud environment, production deployment, shared-volume reset, credential reset, or RLS weakening was used.

## 2026-12-08 Purchasing receipt vertical closure — source `0dc095f945a0334c05607d2e6ba681bf09ff2996`

This section is the current evidence for the first vertical workflow. Earlier sections remain historical and are not silently promoted to current proof.

- Runtime: disposable PostgreSQL 18 container `todir-purchasing-vertical-20261208`, host port `15433`, database `todir_purchasing_vertical_20261208`, with isolated clone `todir_quality_acceptance_vertical_20261208`. Canonical DbMigrator applied 321 ordered scripts from 29 module manifests; Development Seed version `2026-10-10` completed. The shared PostgreSQL volume on port `15432` was not modified.
- Migration: `purchasing-forward-fix-receipt-payload-hash.sql` applied through DbMigrator with separate admin/runtime credentials. The clone query recorded 8/8 receipt links with non-null 64-character payload hashes.
- Focused executable proof: `dotnet test ...QualityBackendAcceptanceTests...` filtered to QA-11 and QA-11b passed 2/2. QA-11 proves the real Purchasing receipt creates Inventory movement and source linkage; QA-11b proves exact replay and changed-payload rejection for the same idempotency key.
- Owner/API proof: Purchasing module tests passed 10/10; real API physical receipt passed 1/1; real procure-to-receipt workflow passed 1/1. The API route revalidates the Inventory-owned `inventory.receipt.confirm` permission for every requested warehouse branch or branchless legal-entity scope.
- Regression proof: Quality backend acceptance passed 30/30 with the local RabbitMQ credentials; Inventory module tests passed 16/16; Architecture tests passed 23/23; API Release and DbMigrator Release builds passed with 0 warnings and 0 errors.
- Corrections made after executable failures: added forward-only receipt payload hashing and replay conflict validation; corrected the stale test fixture permission to the canonical receipt-confirm permission; normalized non-valuated receipt cost before Inventory valuation; fixed nullable database scalar handling in the replay path.
- Explicit boundary: this closes the first bounded Purchasing receipt slice, not the complete Inventory mission. Partial multi-line discrepancy handling, branch revocation, the full Quality/Inventory/Ledger financial reconciliation, and recovery after Purchasing completion failure remain mandatory open work. No cross-module atomicity claim is made from Inventory-only transaction coverage.

## 2026-12-08 Sales/POS vertical closure — source `e6b7825df615c88aefe14b55918ddb745493dfd1`

- Runtime: fresh disposable PostgreSQL database `todir_pos_full_acceptance_20261208` on host port `15433`; canonical migration/seed completed with 321 ordered scripts, 29 manifests, and Development Seed `2026-10-10`. Shared port `15432` remained untouched.
- Sales proof: `SalesIdentityAuthorizationAcceptanceTests.SalesOwnerCanReadConfirmAndFulfillIsolatedOrder` passed 1/1; `CrossOwnerAcceptanceTests` passed 5/5, including owner-commit-before-support-completion recovery and authoritative Sales return handoff.
- POS proof: `PosAcceptanceIntegrationTests` passed 16/16. The class covers anonymous and named checkout, card/cash retry and recovery, credit sale, split tender/webhook, exchange, manager variance/offline conflict authorization, catalog/report bounded reads, serial race, concurrent return quantity, lot/serial restock and session-close race.
- Fixture corrections were contract-preserving: fractional quantity now uses seeded `EG-2-0005` (`KG`) instead of `EG-2-0001` (`PACK`); Perpetual receipts provide explicit `unitCost=1 EGP`; return reconciliation asserts Inventory `Return`; offline package proof supplies the documented signing secret. These changes expose and verify existing domain rules rather than relaxing them.
- Initial full POS run on a reused acceptance database was not accepted because prior mutating cases contaminated shared state and exposed missing test setup. A fresh database rerun after the fixture corrections is the authoritative `16/16` result.
- Boundary: this proves the Sales/POS slice and does not close remaining Purchasing financial reconciliation, Warehouse/Location transfer, physical count, Manufacturing/Service/Projects/FixedAssets integration, full T01–T48/IN00–IN35 coverage, performance/user-effort envelope, or final operational acceptance.

## 2026-12-08 Transfer retry and frontend boundary closure — source `2b9cd298f8a0115bd7801a14542c4052c70d7e4d`

- Real browser command: `pnpm --dir frontend test:e2e tests/e2e/inventory-real-stack.spec.ts` with `TODIR_DATABASE_CONNECTION` bound to `todir_pos_full_acceptance_20261208` on host port `15433`; result `2 passed (31.1s)`. The run used real authentication, API, PostgreSQL data, Vite, and Chromium with one worker.
- Visual evidence: fresh `01-overview-ar.png`, `04-transfer-modal-ar.png`, `06-receive-mobile-ar.png`, and `07-overview-mobile-en.png` were inspected. The transfer form shows no arbitrary warehouse/quantity/UOM values; both operational and posting dates are visible. English navigation is English while seeded Arabic business data remains preserved. No document overflow was observed in the mobile journey.
- Reliability correction: `ReceiveTransferModal` retains one idempotency key across retry for the same quantity and date payload, rotates the key only when payload values change, and validates `postingDate >= operationalDate`. This protects a committed receipt from duplicate creation after a lost response while allowing a deliberate changed payload to be a new command.
- Architecture correction: Purchasing receipt screens now import Inventory hooks through `inventory/public.ts`; `pnpm run architecture:frontend` passed boundary, fixture, and localization checks.
- Current frontend gates after this source change: `pnpm run typecheck` PASS; `pnpm run architecture:frontend` PASS; `pnpm run api:drift` PASS for 64 API paths; `pnpm run test:frontend` PASS 321/321; `pnpm --dir frontend build` PASS with only existing chunk-size warnings.
- Boundary: this closes only the transfer-form retry and frontend boundary defects. It does not prove a committed multi-line transfer mutation, authorization revocation, physical-count acceptance, owner-module financial integration, complete T01–T48/IN00–IN35 coverage, or module completion.

## 2026-12-08 Transfer receipt backend replay closure — source `cbf45bf2226f635ace81ba21a53e54bd7ddb8d10`

- Disposable runtime: `todir_transfer_acceptance_20261208` on the owned PostgreSQL container host port `15433`; shared port `15432` and its volume were untouched. Canonical DbMigrator applied 322 ordered scripts from 29 manifests, including `inventory-forward-fix-transfer-receipt-request-hash.sql`; Development Seed version `2026-10-10` completed with separate admin/runtime credentials.
- Focused owner regression: `dotnet test backend/Tests/Modules/Inventory/InventoryTests.csproj --configuration Release --no-build --nologo` passed `16/16` in 5 seconds. The transfer case now proves exact replay with the same quantity/dates/key and rejects a changed posting date with the same key.
- Persistence query: `transfer_receipts=1`, `hashed_receipts=1`, `valid_hashes=1` in `business_inventory.transfer_receipt`.
- Build gates after the correction: Inventory, DbMigrator, and InventoryTests Release builds each passed with 0 warnings and 0 errors.
- Boundary: this hardens transfer-receipt idempotency but does not by itself prove the complete transfer API/browser mutation journey, branch revocation, partial-dispatch recovery, financial owner integration, or the remaining Inventory mission oracles.

## 2026-12-09 Purchasing recovery and policy closure — source `ea2c8829`

- The baseline `inventory-schema.sql` was restored byte-for-byte to the previously applied baseline and was not rewritten to retain the transfer-hash column. The transfer-hash change remains in `inventory-forward-fix-transfer-receipt-request-hash.sql`.
- DbMigrator contains a narrowly scoped checksum compatibility transition for the exact intermediate Inventory checksum. It updates only the recorded checksum, preserves migration identity and `applied_at`, and continues to reject arbitrary checksum drift.
- Purchasing now validates configured `Disallow`, `Tolerance`, `Approval`, and `Allow` semantics before calling Quality or Inventory. The two forward-only Purchasing migrations remove the contradictory received upper bound while retaining non-negative quantities and the `cancelled + closed_short <= ordered` invariant. Over-received successful receipts are represented as `OverReceivedException`.
- The stale recovery path passes the original receipt payload hash to `ApplyReceiptAsync` after refreshing only the current PO version. This prevents false idempotency conflicts without changing the public request contract.
- This slice is accepted as an intermediate vertical result only. It does not close remaining INV-01–28, T01–T48, IN00–IN35, transfer custody/revocation, counting/scanner, owner-module financial integration, large-population or performance/user-effort requirements.

## 2026-12-09 Receipt admission and transfer mutation continuation — source `f8bce6e47449d43fe0fd311f9f3a8bf98ba4de44`

- Concurrent admission command: `dotnet test backend/Tests/Integration/IntegrationTests.csproj -c Release --no-build --filter 'FullyQualifiedName~QualityBackendAcceptanceTests.Qa11' --logger 'console;verbosity=normal' --nologo`, with `TODIR_DATABASE_CONNECTION` bound to `todir_quality_acceptance_vertical_20261208` on local PostgreSQL 15433 and RabbitMQ `/erp-dev`; result **5/5 passed** (QA-11, QA-11b, QA-11c, QA-11d, QA-11e).
- QA-11e used two distinct idempotency keys against the same seeded PO quantity. The tenant/entity/PO-scoped PostgreSQL advisory admission lock was held through policy, Quality, Inventory, and Purchasing completion; exactly one command committed and the loser was rejected as a valid stale/over-receipt outcome. The fixture asserted one Purchasing Inventory operation, one receipt link, one Receiving inspection increment, and no excess received quantity.
- Transfer mutation command: `dotnet test backend/Tests/Modules/Inventory/InventoryTests.csproj -c Release --no-build --logger 'console;verbosity=minimal' --nologo`, with `TODIR_INVENTORY_TEST_CONNECTION` bound to fresh `todir_inventory_final_20261209b` on local PostgreSQL 15433; result **17/17 passed** in approximately 6 seconds. The fresh database was migrated and seeded through the canonical DbMigrator (324 ordered scripts, Development Seed 2026-10-10). A rerun against the previously mutated `todir_inventory_final_20261209` correctly failed with `inventory.insufficient_stock`; it is not acceptance evidence.
- `InstantAndInTransitTransfersConserveStockAndAreReplaySafe` proved actual Instant stock movement, InTransit dispatch into custody, partial receipt, final receipt, exact replay after completion, changed-payload rejection, and source/destination conservation. The completed-transfer repository correction performs idempotency lookup before status rejection; it does not relax quantity or lifecycle validation.
- Frontend correction: the Instant transfer modal now calls the existing `shipTransfer` capability after successful creation, in the same explicit confirmation flow. Existing frontend checks after this change remained green: typecheck, frontend architecture/localization, API drift (64 paths), unit suite 321/321, and Vite Release build. This is not browser mutation evidence; the current browser journey remains a read/form proof and must be extended for final operational acceptance.
- No shared PostgreSQL 15432 data, credentials, RLS, GitHub Actions, or external infrastructure was changed. The 2026-12-08 full Quality 30/30 and earlier owner-suite results remain historical accepted evidence; the latest focused QA-11 result is the current post-change receipt evidence.

## 2026-12-09 Physical count controls and committed browser transfer — source `4858777d70783c6d48257cd4f606733b0fbd0280`

This section supersedes only the earlier browser/form limitation for the covered journeys. It does not close the broader Inventory mission.

- Local runtime: disposable PostgreSQL database `todir_inventory_accept_20261209` on host port `15433`, canonical DbMigrator with separate admin/runtime credentials, Development Seed `2026-10-10`, API `127.0.0.1:5080`, AnalysisWorker `127.0.0.1:5092`, Vite `127.0.0.1:5173`, and one Chromium worker. Shared PostgreSQL port `15432` and its volumes were not modified.
- Migration proof: fresh counting runtime `todir_inventory_counting_20261209b` and upgrade runtime `todir_inventory_final_20261209b` applied/verified 325 ordered scripts from 29 manifests. No migration history was rewritten.
- Backend command: `dotnet test backend/Tests/Modules/Inventory/InventoryTests.csproj -c Release --no-build --nologo` against fresh `todir_inventory_full_20261209` — **19/19 passed**. The added PostgreSQL cases prove blind redaction, bounded all-or-nothing batch entry with row errors, submit/approve separation of duties, policy/cutoff posting protection, and post-snapshot movement reconciliation.
- Large-count command: dedicated PostgreSQL integration case `PhysicalCountHandlesThousandPositionsAndMovementReconciliation` against `todir_inventory_counting_20261209b` — **1/1 passed**, approximately 65 seconds for 1,000 positions. This is a bounded local measurement, not production capacity certification.
- Frontend gates after the final UI corrections: `pnpm run typecheck` **PASS**; `pnpm -w run architecture:frontend` **PASS**; `pnpm -w run localization:verify` **PASS**; `pnpm -w run api:drift` **PASS** for 64 paths; `pnpm run test:frontend` **321/321 passed**; `pnpm --dir frontend build` **PASS** with only existing chunk-size warnings.
- Real browser command: `pnpm --dir frontend exec playwright test tests/e2e/inventory-real-stack.spec.ts` with real login, API, PostgreSQL, Vite and Chromium and no financial/auth mocks — **4/4 passed**. The journeys cover populated overview/workspaces, English navigation plus mobile layout, a real Instant transfer mutation, and inline count batch entry.
- Transfer browser oracle: selected seeded SKU `EG-2-0001`, created an Instant transfer from `MAIN - المخزن الرئيسي` to `CAIRO-DC - مركز توزيع القاهرة`, observed successful create and ship responses, reloaded the page, and verified persisted row status `تم الاستلام`. The inspected screenshot is `artifacts/inventory-implementation-20261208/screenshots/09-transfer-instant-ar.png`.
- Count browser oracle: created a real count session, entered an explicit `0` through the batch endpoint, closed and reloaded, reopened the same count, and verified the persisted zero input. The inspected screenshot is `artifacts/inventory-implementation-20261208/screenshots/08-count-inline-batch-ar.png`.
- Defects corrected from this real run: the shared Catalog ProductPicker/ComboBox left a required selected-product input visually empty and blocked native submission; the shared input is now controlled and displays the selected label. The transfer status badge previously treated backend `Received` as the default draft label; localized `Received` mapping was added in Arabic and English.
- Financial and scope boundary: this evidence proves only the covered local Inventory transfer/count journeys. It does not claim transfer multi-line documents, permission revocation across transitions, blind/scoped approval browser journeys, remaining owner-module integrations, complete T01–T48/IN00–IN35 acceptance, production capacity, or module completion.

## 2026-12-09 Warehouse-scoped transition authorization — source `962ec9f12f50a2c3484af21855d978413d86ad1a`

- Correction: transfer creation now authorizes both persisted source and destination warehouse scopes. Shipment resolves the persisted source warehouse before checking `inventory.transfer.ship`; receipt resolves the persisted destination warehouse before checking `inventory.transfer.receive`. Physical-count create uses the requested warehouse and all line-entry, submit, approval, and posting mutations resolve the persisted count warehouse before checking their permission.
- The route layer no longer relies on generic legal-entity permission for these mutations. A missing transfer/count identity falls through to the existing entity authorization and domain not-found path; it does not invent a warehouse scope.
- Fresh local verification: `todir_inventory_scope_20261209` on PostgreSQL host port `15433`; DbMigrator `--seed development` applied/verified **325 ordered scripts** from 29 manifests. `dotnet test backend/Tests/Modules/Inventory/InventoryTests.csproj -c Release --no-build --nologo` — **19/19 passed** after this source change. `dotnet test backend/Tests/Integration/IntegrationTests.csproj -c Release --no-build --filter FullyQualifiedName~ApiCompositionTests --nologo` with `SEED_DEFAULT_PASSWORD` — **5/5 passed**. `dotnet test backend/Tests/Architecture/ArchitectureTests.csproj -c Release --no-build --nologo` — **23/23 passed**. API Release build — **0 warnings, 0 errors**.
- The first Inventory rerun against the already-mutated `todir_inventory_full_20261209` correctly failed one conservation test with `inventory.insufficient_stock`; it was discarded as contaminated runtime evidence. The fresh `todir_inventory_scope_20261209` rerun is authoritative.
- Acceptance boundary at that historical checkpoint: this was route-level implementation and clean backend regression evidence before the dedicated API actor/revocation acceptance. The current source `7e6192a4a855b0a8b001fa25fe574c4328ed3e64` adds the real API proof; browser custody/revocation evidence remains open.

## 2026-12-09 Physical-count location scope — source `9e417f1378e896556c28b9c58d5aa2350e6902ba`

- Correction: `CreatePhysicalCountRequest` now accepts an optional `LocationScopeId`. The server verifies that the location belongs to the selected active warehouse and can hold stock, persists the scope, snapshots only balances in that location, and exposes the human-readable scope name in the count list. Omitting the scope preserves the existing warehouse-wide behavior.
- Migration: `inventory-forward-fix-physical-count-location-scope.sql` is forward-only and leaves `inventory-schema.sql` unchanged. The first disposable migration attempt surfaced PostgreSQL `42501` during foreign-key validation because both referenced tables were `FORCE ROW LEVEL SECURITY`. The migration was corrected to temporarily use `NO FORCE` only during owner-side FK validation and restore `FORCE` before the script ends; the final runtime query confirmed `location|t|t` and `physical_count|t|t` for RLS and force-RLS.
- Fresh runtime: `todir_inventory_scope_location_full_20261209` on local PostgreSQL host port `15433`, separate admin/runtime credentials, canonical Development Seed. DbMigrator applied/verified **326 ordered scripts from 29 module manifests**; `platform_migration.applied_script` contains the new `inventory-forward-fix-physical-count-location-scope.sql` under module `inventory`.
- Focused independent oracle: `dotnet test backend/Tests/Modules/Inventory/InventoryTests.csproj -c Release --no-build --filter FullyQualifiedName~PhysicalCountLocationScopeCapturesOnlyTheSelectedLocation --logger 'console;verbosity=normal' --nologo` against `todir_inventory_scope_location_20261209` — **1/1 passed**. It created two locations, received stock into both, created a `Cycle` count scoped to one location, asserted one line at the selected location with the expected quantity, and asserted the list returned the scope name.
- Full affected backend oracle: `dotnet test backend/Tests/Modules/Inventory/InventoryTests.csproj -c Release --no-build --logger 'console;verbosity=normal' --nologo` against the fresh full runtime — **20/20 passed** in 49.5 seconds, including the existing 1,000-position count/reconciliation case.
- Final gates after the source change: API Release build **0 warnings/0 errors**; Architecture **23/23**; API composition **5/5**; migration policy **329 SQL files validated**; API drift **64 paths validated**; frontend typecheck, architecture, localization, and unit suite **321/321**; Vite Release build **passed** with existing chunk-size warnings only.
- Acceptance boundary: PostgreSQL proves the scoped-count mutation and persistence. A dedicated real-browser scoped-location mutation and the broader transfer revocation/multi-line custody, owner integration, performance, user-effort, and T01–T48/IN00–IN35 closure remain open. No module completion or production capacity is claimed.

## 2026-12-09 Session-wide physical-count scanning — source `263c8b94f0a3bcc26f6abbed784fa3aeafa98d86`

- Production correction: added `POST /api/v1/inventory/legal-entities/{entityId}/counts/{countId}/scan`. The command resolves an active Catalog/Inventory code, locks the count session, matches only persisted lines in that session, and updates the matched line inside the same transaction. Product and location codes that match multiple session lines return `inventory.scan_ambiguous`; no match returns `inventory.scan_not_in_count`; blind sessions receive aggregate progress only and never line expected/count values.
- Frontend correction: the count detail flow now uses the session scan endpoint, clears the scan input, refreshes progress and the current page after a durable server mutation, and no longer reports a valid scan as missing merely because its line is on another page. Error copy is localized in English and Arabic and asks for a more specific lot/serial code when identity is ambiguous.
- Focused command against fresh local PostgreSQL `todir_inventory_scan_accept_20261209`: `dotnet test backend/Tests/Modules/Inventory/InventoryTests.csproj -c Release --no-build --filter FullyQualifiedName~PhysicalCountScanResolvesAcrossTheSessionAndRejectsAmbiguousMatches --logger 'console;verbosity=normal'` — **1/1 passed**. The fixture used one lot-tracked product in two locations, proved a full-session product scan is rejected as ambiguous, then proved the same scan succeeds in a location-scoped session and persists one counted line.
- Full command on the same fresh database: `dotnet test backend/Tests/Modules/Inventory/InventoryTests.csproj -c Release --no-build --logger 'console;verbosity=minimal'` — **21/21 passed** in approximately 50 seconds, including the existing 1,000-position and location-scope cases. The earlier `20/21` rerun on a previously mutated database failed `InstantAndInTransitTransfersConserveStockAndAreReplaySafe` with `inventory.insufficient_stock`; it was discarded as contaminated evidence. A fresh migrated/seeded database rerun is the authoritative 21/21 result.
- Build evidence after the source change: `dotnet build backend/Api/Api.csproj -c Release --no-restore` and `dotnet build backend/Tests/Modules/Inventory/InventoryTests.csproj -c Release --no-restore` both passed with 0 warnings and 0 errors. Existing frontend checks after the corresponding UI source change remain valid: TypeScript typecheck, architecture/localization, unit 321/321 and Vite Release build.
- Acceptance boundary: this closes the backend session-scan implementation and PostgreSQL proof only. A real browser scan across a non-current page, ambiguous lot/location/serial interaction, transfer multi-line custody/revocation, blind/scoped approval browser evidence, owner integrations, performance/user-effort, and complete T01–T48/IN00–IN35 acceptance remain open. No module completion or production capacity is claimed.

## 2026-12-09 Physical-count scan replay safety — source `7d849263dd1598e39f980ffdb20a31cedd1087ef`

- Contract correction: `EnterPhysicalCountScanRequest` now requires `CommandId`. Inventory persists the command under `(tenant, legal entity, count session, command id)` with a SHA-256 payload hash and matched line identity. The count row is locked before replay lookup, so concurrent or lost-response retries cannot double-count.
- Exact replay behavior: the same code, quantity, and command identity returns the prior line and current summary without incrementing. A changed quantity with the same command identity returns `inventory.idempotency_conflict`. A new physical scan receives a new identity and increments normally. The durable table has tenant RLS and runtime grants through a forward-only migration; `inventory-schema.sql` was not modified.
- Frontend behavior: the scan modal keeps the pending command identity after a failed request and reuses it for the retry. On success it clears the identity; the next physical scan generates a new identity. This preserves lost-response recovery without confusing a retry with a new physical observation.
- Fresh runtime: `todir_inventory_scan_replay_20261209`, canonical DbMigrator and Development Seed, **327 ordered scripts**. Focused `PhysicalCountScanResolvesAcrossTheSessionAndRejectsAmbiguousMatches` passed **1/1** with ambiguity, successful scan, exact replay, and changed-payload rejection. Full Inventory PostgreSQL suite passed **21/21** in approximately 50 seconds.
- Acceptance boundary: durable scanner replay is now proven at the backend/database layer. Real browser lost-response simulation, transfer multi-line custody/revocation, scoped actor permissions, remaining owner integrations, performance/user-effort, and complete T01–T48/IN00–IN35 acceptance remain open. No module completion or production capacity is claimed.

## 2026-12-09 Multi-line transfer documents — source `2c834d66543c754edc52975883a55e2eef6e434b`

- Added `inventory_transfer_document` and `inventory_transfer_document_line` through the forward-only `inventory-forward-fix-transfer-documents.sql` migration. Both tables use tenant RLS, forced RLS, stable composite ownership keys, and explicit header/line identities. Existing `inventory_transfer` and `transfer_receipt` records remain the movement and custody source of truth.
- Added additive API contracts for document creation, retrieval, and source-side document shipping. Each line is validated against Catalog/UOM/Inventory tracking rules before persistence. Document idempotency rejects changed payloads and exact replay returns the same header and line identities.
- Document shipping is explicitly recoverable per line: if a later line cannot ship, already shipped lines remain visible and retry does not duplicate stock. Existing per-line receipt transitions update the document line and header custody status.
- Focused real-stack proof: `todir_inventory_transfer_doc_20261209b`, **328 ordered scripts**, Development Seed 2026-10-10, separate admin/runtime roles, `MultiLineTransferDocumentHasStableLinesAndRecoverableShipping` **PASS 1/1**. Inventory and API Release builds **PASS with 0 warnings/errors**.
- A full Inventory-suite rerun was attempted on fresh `todir_inventory_transfer_doc_20261209d` after this change. Docker Desktop became unavailable and Npgsql reported `Exception while reading from stream`; subsequent Docker commands returned `Docker Desktop is unable to start`. This is recorded as **INTERRUPTED**, not PASS. The prior 21/21 suite remains historical evidence for the earlier source and does not replace the required post-change full gate.
- The focused fixture was then corrected to create its own source/destination warehouses and receive two units locally, avoiding contamination of canonical seed stock. The corrected focused test passed **1/1** and the test project built with 0 warnings/errors. A new fresh-suite attempt on `todir_inventory_transfer_doc_20261209f` reached seed but PostgreSQL was terminated with `57P01`; Docker then became unavailable again. The full post-correction suite remains **unverified**.
- Docker Desktop was recovered by starting the installed local binary and resuming the disposable PostgreSQL container. Fresh `todir_inventory_transfer_doc_20261209f` migration/seed completed at **328 ordered scripts** with Development Seed 2026-10-10, and the corrected full Inventory PostgreSQL suite passed **22/22** in approximately 51 seconds. This is the authoritative post-change Inventory result; the earlier `57P01` interruption remains historical only.

## 2026-12-09 Transfer-document read authorization — source `253f144d7ee59c9ed9dfa0798c350d3797c05fbc`

- Corrected the transfer-document detail GET boundary so it resolves the persisted source and destination warehouses and checks the actor against the permitted read/transfer permissions at those warehouse scopes. A branch/entity-scoped actor is no longer granted detail access solely by a legal-entity permission. The response contract contains quantities and custody status only; no unit cost or valuation fields are exposed, preserving cost protection.
- Local API Composition ran against `todir_inventory_transfer_doc_20261209f` with `TODIR_DATABASE_CONNECTION` and `SEED_DEFAULT_PASSWORD=TodirDev2026!`: **5/5 PASS**. API Release build remained **0 warnings / 0 errors**.

## 2026-12-09 Scanner browser replay — source `03a29f332732fbf385e361ccffa484a4c666767b`

- Added a real Playwright route test using the seeded Arabic inventory workflow and `EG-1-0002`. The first scan request was allowed to reach the API and its response was intentionally dropped after processing; the browser retry reused the retained command identity. The replay returned **HTTP 200**, preserved the count-session line total, and reported **exactly one counted line**. Targeted real-stack Playwright: **1/1 PASS** on the local PostgreSQL runtime `todir_inventory_transfer_doc_20261209f` after the Debug API was rebuilt from the current source.
- This is browser proof for lost-response replay/no-double-counting. It does not close the remaining blind/scoped approval journeys, transfer actor revocation journey, or the broader T01–T48/IN00–IN35 matrix.

## 2026-12-09 Final Inventory browser slice — source `716296564bac6a7abec85032d0e213e5014854fa`

- Removed internal transfer UUIDs from the user-facing transfer list; actions continue to use the stable internal identity without exposing it as a business reference. The transfer browser assertion now identifies the newest committed row by persisted business state rather than reading a UUID from the screen.
- Fresh runtime `todir_inventory_browser_20261209h`, canonical Development Seed 2026-10-10, separate admin/runtime credentials, **328 ordered scripts**. Complete real-stack Chromium file `tests/e2e/inventory-real-stack.spec.ts`: **5/5 PASS** in 40.2 seconds. The prior 1/5 result on `todir_inventory_transfer_doc_20261209f` was caused by repeated test mutations exhausting disposable stock and is retained as historical fixture contamination evidence; it is not used as acceptance.

## 2026-12-09 Multi-line destination receipt and custody — source `5a846813dd67039de87ebf8fb6caad3549ea23d8`

- Backend correction: added the document-owned line receipt capability at `/legal-entities/{entityId}/transfer-documents/{documentId}/lines/{lineId}/receipts`. The route resolves the persisted destination warehouse before checking `inventory.transfer.receive`; it delegates movement, idempotency and valuation conservation to the existing Inventory transfer receipt contract and returns the document projection. No unit cost or valuation fields were added to the public document response.
- Real PostgreSQL fixture: on fresh `todir_inventory_transfer_doc_20261209j`, the multi-line document shipped two durable lines, received line one for `0.5`, completed its remaining `0.5`, then received line two for `1`. Assertions proved intermediate `PartiallyReceived`, final `Received`, exact requested/received equality, and stable transfer identities. Full Inventory PostgreSQL: **22/22 PASS**. API Composition on the same 328-script runtime: **5/5 PASS**. Release builds for Inventory and API: **0 warnings, 0 errors**.
- Defect corrected during verification: the document aggregate previously reported `Shipped` after one line was `Received` and another remained `Shipped`; the aggregate now reports `PartiallyReceived` until every line is received. Exact replay and changed-payload protection remain owned by the existing receipt contract.
- Acceptance boundary: this is backend/PostgreSQL proof only. Destination-only actor authorization, revocation between shipment and receipt, real API HTTP mutation, multi-line browser receipt UX, blind/scoped approval browser journeys, remaining owner integrations, performance/user-effort, and complete T01–T48/IN00–IN35 acceptance remain open. No module completion or production capacity is claimed.

## 2026-12-09 Populated blind-count browser presentation — source `125fd8dbcb0e6fc8013a8c14cb153a86bd2ca9ce`

- Fresh local runtime `todir_inventory_browser_20261209k` used canonical Development Seed 2026-10-10, PostgreSQL on host port 15433, runtime credentials, and the local API/Vite/Chromium stack. The complete `tests/e2e/inventory-real-stack.spec.ts` passed **6/6** in **29.9 seconds**.
- The new journey created a blind count on `MAIN - المخزن الرئيسي`, confirmed the server returned a populated count, opened the real detail dialog, and asserted the market-language notice `جرد أعمى - الكمية الدفترية محجوبة عن موظف العد لضمان النزاهة`. It also asserted that `الكمية الدفترية` and `الفرق` column headers are absent, protecting expected quantities and variance from the counter. Screenshot: `artifacts/inventory-implementation-20261208/screenshots/10-count-blind-ar.png`.
- Frontend typecheck passed after the acceptance test change. The previous two failed attempts were not accepted: one used a location with no seeded stock and returned zero lines; the other was a transient session-load failure before the API was available. The final run was repeated after the test correction and passed.
- Acceptance boundary: this proves populated blind-data presentation, not the complete approval/posting workflow. Independent blind approver authorization, risk-based approval/browser mutation, location-scoped populated browser data, multi-line transfer browser custody, remaining owner integrations, performance/user-effort, and complete T01–T48/IN00–IN35 acceptance remain open. No module completion or production capacity is claimed.

## 2026-12-09 Owner-module probe — historical, superseded by source `73fbd24718bd486ed72feac35d6cc807bc564a82`

- Service: fresh dedicated `todir_service_acceptance_20261209m`, canonical Development Seed 2026-10-10, runtime role `erp_app`, and `TODIR_SERVICE_TEST_CONNECTION` set. `dotnet test backend/Tests/Integration/IntegrationTests.csproj -c Release --no-build --filter FullyQualifiedName~ServiceCrossModuleAcceptanceTests` — **2/2 PASS**.
- Projects: the bounded combined command produced **12 passed, 4 failed, 2 skipped, total 18** across the selected Service/Projects/Manufacturing classes. The Service failures before the dedicated rerun were guard failures due to a missing required environment variable and are not acceptance evidence. Current Projects failures remain mandatory: `PJ15 real supplier invoice actual reduces project commitment without double count` fails at `planning.budget_bucket_required` during Purchasing setup; `PJ45 real Projects source event flows through local RabbitMQ Worker and Inbox exactly once` fails RabbitMQ authentication with `ACCESS_REFUSED`. The two Manufacturing tests were skipped by their existing acceptance conditions. No result was converted to PASS or waiver.
- Acceptance boundary: Service cross-module proof is closed for the two executable cases. Projects Planning fixture correctness, RabbitMQ credentials/worker proof, remaining owner integrations, transfer actor revocation, scoped-count browser mutation, approval/posting, performance/user-effort, and complete T01–T48/IN00–IN35 remain open.

## 2026-12-09 Projects owner recovery — historical evidence retained under source `73fbd24718bd486ed72feac35d6cc807bc564a82`

- `PJ15` fixture correction: the real supplier-invoice actual reconciliation now provisions the required Planning budget-control policy, bucket and successful owner reconciliation before Purchasing admission. Focused `RealSupplierInvoiceActualReconcilesProjectCommitment` passed **1/1** on `todir_inventory_transfer_doc_20261209j`.
- `PJ45` runtime recovery: Docker RabbitMQ was healthy on local `127.0.0.1:5672`, `/erp-dev`, user `todir`; the prior `ACCESS_REFUSED` came from the stale test default password, not broker availability. With the provisioned local credential, the worker reached the real `projects-source-integration` queue. The first authenticated run exposed a timing race in the test assertion: the cost fact was visible before the separate integration evidence/Inbox writes. The acceptance test now waits for `Applied` integration evidence and processed Inbox state. The fresh rerun passed **1/1**, including the cost fact, Applied integration event, processed Inbox record and exact duplicate replay with one fact.
- This closes the two focused Projects probes only. Transfer actor/revocation browser proof, scoped-count browser mutation, blind approval/posting journey, remaining owner integrations, performance/user-effort, and complete T01–T48/IN00–IN35 acceptance remain open.

## 2026-12-09 Transfer authorization and revocation API — current source `7e6192a4a855b0a8b001fa25fe574c4328ed3e64`

- `dotnet test backend/Tests/Integration/IntegrationTests.csproj -c Release --no-restore --filter FullyQualifiedName~InventoryTransferAuthorizationAcceptanceTests` — **1/1 PASS** against `todir_inventory_transfer_doc_20261209j`, local PostgreSQL runtime/admin credentials, and the real WebApplicationFactory HTTP surface.
- The fixture created a real two-line InTransit document. A branch/source-scoped actor shipped successfully; the same actor was forbidden from receiving. A destination-capable actor received the persisted line successfully. After the destination role was revoked and a second document shipped, a fresh session was forbidden from receiving. Cross-entity document access was forbidden. The document GET body was checked for absence of `unitCost` and `valuation` fields. No cost-bearing data was added to the public transfer contract.
- Acceptance boundary: backend source/destination authorization, revocation and cost redaction are proven. Multi-line browser custody, location-scoped populated browser mutation, blind approval/posting, remaining owner integrations, performance/user-effort, and complete T01–T48/IN00–IN35 acceptance remain open.

## 2026-12-10 Multi-line transfer and scoped-count browser closure slice — source `14f972436edae0dd0318a271089d1dd7fc72b495`

- Local runtime: disposable PostgreSQL `todir_inventory_browser_20261209p` on host port `15433`, canonical DbMigrator/Development Seed version `2026-10-10`, runtime API `127.0.0.1:5080`, Vite `127.0.0.1:5173`, one Chromium worker, and no financial/authentication mocks. The seed/migration run applied or verified **328 ordered scripts** from 29 manifests.
- Real browser command: `PLAYWRIGHT_BASE_URL=http://127.0.0.1:5173 pnpm exec playwright test tests/e2e/inventory-real-stack.spec.ts --project=chromium` — **8/8 passed in 45.9 seconds**. The run included populated overview/workspaces, English mobile/navigation, Instant transfer create/ship/refresh, multi-line transfer create/ship/partial receipt/refresh, inline count persistence, populated location-scoped count mutation, populated blind-count redaction, and lost-response scanner replay.
- Multi-line browser oracle: `MAIN - المخزن الرئيسي` to `CAIRO-DC - مركز توزيع القاهرة`, two Catalog-selected `EG-2-0001` lines, explicit quantity `1` and Catalog UOM per line. The browser asserted HTTP `201` creation with two durable lines, HTTP `200` shipment, then received `0.25` on the newest persisted line. After refresh, the selected row was `مستلم جزئياً` and its sibling remained `تم الشحن وفي الطريق`, with remaining in-transit quantities visible. Screenshot: `artifacts/inventory-implementation-20261208/screenshots/12-transfer-multi-line-partial-ar.png`.
- Location-scoped count oracle: `CAIRO-DC - مركز توزيع القاهرة` plus `DEFAULT - موقع افتراضي`; the server returned a populated count, the list exposed `موقع افتراضي`, batch entry persisted explicit zero, and refresh/reopen preserved the zero. Screenshot: `artifacts/inventory-implementation-20261208/screenshots/11-count-location-scoped-ar.png`.
- Screenshot inspection found no internal transfer UUIDs, no technical backend identifiers, no document overflow in the captured desktop views, and truthful Arabic status/quantity presentation. These screenshots prove the covered browser mutations only; they do not prove browser-level permission revocation or blind approval/posting.
- Backend rerun after the source change: fresh `todir_inventory_test_20261209r`, migration/seed with admin credentials and tests with runtime `erp_app`; `dotnet test backend/Tests/Modules/Inventory/InventoryTests.csproj -c Release --no-restore --logger "console;verbosity=minimal"` — **22/22 passed in 50 seconds**. A prior admin-only attempt failed the RLS assertion because PostgreSQL admin bypasses row security; it was discarded and not counted as application acceptance.
- Final frontend/repository gates after the source change: `pnpm run typecheck` PASS; `pnpm run architecture:frontend` PASS; `pnpm run localization:verify` PASS; `pnpm run api:drift` PASS for **64 API paths**; `pnpm run test:frontend` **321/321**; `pnpm --dir frontend build` PASS with existing chunk-size warnings; `pnpm run release:gates` **73 controls validated**; `pnpm run database:migration-policy` **331 SQL files validated**.
- Acceptance boundary: this closes multi-line browser shipment/partial receipt and populated location-scope browser mutation for the covered seed. Blind approval/posting, browser permission revocation/retry, remaining owner-module financial fixtures, large-population/performance/user-effort and complete T01–T48/IN00–IN35 execution remain mandatory. Status remains `NOT_COMPLETE`; no production capacity or module completion is claimed.

## Historical 2026-12-10 individual closure execution — source `62f83216be22c4e02bab505c591792923abbad81`

- Fresh local disposable PostgreSQL database `todir_inventory_closure_20261210v`
  was created without touching the shared 15432 database or existing volumes.
  Canonical DbMigrator/Development Seed completed **328/328** scripts with
  separate admin/runtime credentials.
- `dotnet test backend/Tests/Modules/Inventory/InventoryTests.csproj -c Release
  --no-restore --nologo --logger 'console;verbosity=minimal'` passed **24/24**
  on the fresh runtime. The run includes PostgreSQL reservation concurrency,
  expiry exactly-once, read no-write, FIFO/Moving Average, Ledger fact,
  reversal, lot/serial, count, scanner, transfer and custody assertions.
- The filtered costing suite passed **10/10**, including the independent
  T05 FIFO vector (10@5 + 10@7, issue 12 = cost 64/carry 56) and T06 Moving
  Average vector (value 72/carry 48/average 6).
- The transfer conservation fixture now compares the pre-existing in-transit
  baseline, avoiding a false zero assumption on a reused disposable database.
  The stale z rerun exposed six pre-existing in-transit units and was not
  accepted; the fresh v run is the current result.
- The Inventory recovery runbook is published at
  `docs/runbooks/inventory-operational-recovery.md`. It prohibits manual SQL
  stock correction and covers projection/valuation mismatch, stuck custody,
  failed opening import, recalculation/rebuild and RLS response. IN34 remains
  partial pending a disposable incident drill.
- The large-count fixture also pages the balance projection in ten bounded
  pages and asserts all 1,000 positions plus the final row; targeted run
  passed **1/1** in **44 seconds**.

## 2026-12-10 Exact quantity, status and valuation closure — source `7bd121c3db0823bd68aed63178de8c3b9cecf38a`

- Added three independent PostgreSQL acceptance fixtures to
  `InventoryPostgresIntegrationTests`: T01 exact receipt/issue/reservation and
  release availability, T02 frozen Catalog UOM factor 12 through reservation,
  carton issue and return, and T04 two-command issue concurrency.
- Clean disposable runtime `todir_inventory_closure_20261210aa` completed the
  canonical 328-script migration and Development Seed. The full Inventory
  project passed **28/28 in 53 seconds** with `erp_app`; the test process did
  not use the admin connection.
- Exact results: T01 `on-hand=70, reserved=20, free=50`, then
  `on-hand=70, reserved=0, free=70`; T02 reservation/issue/return each used
  12 base units and all movement rows stored factor 12; T04 admitted one of
  two competing issues of 8 from free 10 and left `on-hand/free=2/2`.
- The valued fixture now asserts `Reconciled`, EGP, equal Inventory/Ledger
  carrying values, zero difference, and signed valued movement quantity 1
  (receipt 2 less issue 1). This is the bounded evidence recorded for T47,
  IN19, IN22 and IN23; owner-module production/output, period-lock,
  multi-currency and scale matrices remain open.
- T12 quality-status fixture passed on clean PostgreSQL: after moving 15 to
  `QualityHold`, total on-hand remained 100 with Available 85; releasing 5
  restored Available 90 and left QualityHold 10.

## 2026-12-10 Integrated closure continuation — source `d4c6b8db`

- Added the independent `PhysicalCountReconcilesPostSnapshotMovementAndZeroVarianceWithoutExtraMovement`
  PostgreSQL oracle. On fresh `todir_inventory_closure_20261210ac`, the focused
  run passed **2/2** with the valued FIFO/lineage fixture: expected 20, issue 3,
  entered 16, variance -1 and final on-hand 16; the second count entered 16,
  posted variance 0, preserved movement-history cardinality and left on-hand 16.
- The full fresh `todir_inventory_closure_20261210ad` run passed **29/29 in
  1:08** after canonical **328/328** migration/seed. The serial path now also
  asserts that a consumed serial cannot be issued a second time. The valued
  reversal path queries history and proves the original Receipt movement remains
  beside a separate Reversal movement, with the Ledger reversal fact present.
- These results are the current exact evidence for bounded T15, T17, T20, T47,
  IN19, IN22, IN23 and IN24. They do not prove the open Purchasing/Manufacturing
  valuation contract, cross-period reversal, multi-currency, browser
  revocation/recovery, performance or IN34 drill requirements.
- `todir_quality_acceptance_ae` completed the canonical seed, but the broad
  Quality/Purchasing class run was not accepted: repeated 15-second Npgsql
  connection-open timeouts occurred during the per-test factory sequence. The
  owned process was stopped after the repeated symptom; this is recorded as an
  environment/runtime acceptance gap, not a PASS or a waived product failure.
- Local recovery evidence: launching `C:\Program Files\Docker\Docker\Docker Desktop.exe`
  did not restore the engine; `com.docker.service` remained `Stopped`, and
  `docker version` / `docker ps` hung until the owned commands were stopped.
  `Test-NetConnection 127.0.0.1 -Port 15433` returned TCP reachable, but a
  direct Npgsql admin open timed out. The exact attempted administrative
  operation `Start-Service -Name com.docker.service` failed with
  `Cannot open 'com.docker.service' service on computer '.'`. The minimum
  external intervention is an interactive Administrator start/recovery of the
  Docker Desktop service; no volume reset, credential change or RLS bypass is
  required.

## Resume runtime verification — 2026-12-10

- After the administrator restart, Docker Desktop processes were present and
  responsive, but `docker context ls` showed the active `desktop-linux` named
  pipe and `docker --context desktop-linux info` still hung. `com.docker.service`
  remained `Stopped`; no container/volume operation was attempted.
- The governed native alternatives were inspected without changing them.
  PostgreSQL 17/18 services reported `Running`, but their listener ownership
  was inconsistent with service state. Direct Npgsql probes reached native
  ports 5432 and 5433, then failed closed with `28P01` for both `postgres` and
  `erp_app` using the previously authorized disposable password. The native
  `pg_hba.conf` requires `scram-sha-256`; no credential reset or bypass was
  attempted.
- Consequently, no new owner, browser, performance or recovery acceptance was
  executed after resume. The next executable action remains Docker engine
  recovery or provision of the already-governed native PostgreSQL credentials,
  followed by the existing T30/T33 and Closure Ledger queue.

## 2026-12-10 Runtime recovery and cross-owner continuation — source `0dd6a8b5ac67b24896b2aed3cd51bb75bbd3c9e7`

- The authorized Docker runtime is healthy without relying on
  `com.docker.service`: WSL 2 reports `docker-desktop` running, the
  `desktop-linux` context responds with Docker client/server `29.2.1`, and the
  existing `todir-inventory-acceptance-20261210` container was started without
  changing volumes, credentials or RLS. PostgreSQL 18.6 reached
  `accepting connections` on host port `15433`.
- Separate authenticated probes passed: admin `postgres` connected to the
  server, runtime `erp_app` connected to `todir_inventory_closure_20261210ad`,
  runtime role access read an Inventory table under tenant context, and a
  runtime query of `platform_migration` was denied as expected.
- The fresh `todir_quality_acceptance_20261210ah` seed completed **328/328**.
  `QualityBackendAcceptanceTests` QA-11 filtered acceptance passed **5/5** in
  **31 seconds**, including concurrent Purchasing admission, stale-completion
  recovery, exact replay/changed-payload rejection, policy admission before
  Inventory, and no orphan Inventory/Quality effects.
- The fresh `todir_mfg_p0_20261210ai` seed completed **328/328**;
  `ManufacturingP0PostgresAcceptanceTests` passed **2/2**. The fresh
  `InventoryPostgresIntegrationTests.ReceiptReplayIssueAndBalanceUseRealPostgresAndCatalogConversions`
  run on `todir_inventory_closure_20261210ai` passed **1/1**, proving the
  valued Inventory/Ledger EGP reconciliation, signed quantity, original and
  reversal lineage, and exact replay/rollback assertions.
- The fresh Ledger fixture
  `ReversalRejectsClosedOriginalDateAndConcurrentDuplicate` passed **1/1** on
  `todir_mfg_p0_20261210ai`: reversal into the closed original period was
  rejected, a valid next-period reversal succeeded, and concurrent duplicate
  reversal admitted only one result. This is owner-period evidence for T33 and
  IN25, not a blanket Inventory cross-period PASS.
- The active queue remains open for the combined Purchasing valuation fixture,
  Inventory-owner cross-period reversal binding, browser revocation/recovery,
  IN33 performance and effort workloads, IN34 disposable drills, and the
  remaining T/IN/INV rows. No production-capacity or module-complete claim is
  made.


# Controlled operational delivery evidence — 2026-12-12

Bounded assignment start: `9475dc910f0ddd814654cd490f878d8baced4506`.
This evidence covers WP-A through WP-D only; the previously suspended
open-ended Inventory mission remains suspended.

## PostgreSQL and API evidence

- `acceptance_inv_bounded_wp_1212`: fresh local disposable PostgreSQL, 337
  ordered migrations, Development Seed; Inventory PostgreSQL tests 35/35 and
  focused integration/authorization/Quality tests 5/5. TRXs:
  `backend/Tests/Modules/Inventory/TestResults/inventory-wp-current.trx` and
  `backend/Tests/Integration/TestResults/inventory-wp-auth-current.trx`.
- Passed Inventory cases include the exact status-availability vector (100
  physical = 60 eligible free + 20 reserved + 15 QualityHold + 5 Damaged),
  atomic receipt and issue batches, invalid-line rollback, exact replay and
  changed-payload conflicts, factor-12 carton conversion, 1,000-position
  counting/movement reconciliation, scan identity ambiguity, opening-batch
  backend recovery, branch scope, and transfer role/revocation. QA-27 passed:
  expired stock remains unavailable to normal issue; authorized quarantine
  preserves stock; approved scrap removes the exact quantity once; replay has
  no duplicate movement/valuation/journal effects.

## Browser evidence

- `acceptance_inv_bounded_ops_final3_1212`: 337 ordered migrations and seed;
  actual browser receipt of one line, then two lines with the server response
  intentionally lost and exact document replay after retry; issue of two lines;
  refresh then asserts each product's on-hand change. Result 1/1. UI actions:
  one-line receipt 6; two-line receipt 12 including one physical confirmation
  and one retry; two-line issue 10. Elapsed browser measurements include catalog
  and API waits and are not employee handling time.
- Fresh screenshots:
  `frontend/artifacts/test-results/inventory-wp-final/17-receipt-multi-line-replayed-ar.png`
  and `18-issue-multi-line-confirmed-ar.png`. Both were opened and inspected;
  replay and successful issue text is accurate, with no technical operation
  reference exposed.
- `acceptance_inv_opening_picker_final_1212`: fresh 337-script migration and
  Development Seed; real browser opening-stock batch test **1/1**. The test
  selects one seeded product, creates the batch (HTTP 201), deliberately drops
  the response, reloads, recovers by the same idempotency identity, posts (HTTP
  200), reloads again, and proves persisted `Posted`/1-of-1 state and exactly
  +2 warehouse physical quantity. The selected product label remains visible
  after posting. A follow-up browser run
  `acceptance_inv_opening_line_correction_final_1212` passed **1/1** for a
  persisted invalid product reference, recovery after reload, UI correction,
  successful post, and exact +2 physical units after another reload. Screenshot:
  `artifacts/inventory-implementation-20261208/screenshots/19-opening-batch-recovered-posted-ar.png`.
  It was opened and inspected after the correction journey.
- Server-paged balance UI passed **1/1** on fresh disposable runtime
  `acceptance_inv_stock_ui_page2_1212` after 337 ordered migrations and the
  Development Seed. The browser created 101 positions in distinct locations,
  verified API pages of 100 and 1 plus summary count 101, searched the product
  in Stock, rendered 100 data rows, navigated to page 2, and rendered the final
  row. Screenshot
  `artifacts/inventory-implementation-20261208/screenshots/20-stock-position-page-two-ar.png`
  was opened and inspected. The initial attempt exposed a test-only non-Guid
  line identity; after correcting it, the next run exposed only a stale
  total-label assertion that is intentionally absent for product-filtered
  results. The final run passed after removing that assertion.
- The earlier full browser campaign had 13 passing cases and two outdated
  stock-page selectors; both were corrected and passed 2/2 in a targeted run.
  The new batch journey above passed 1/1 after fixing two test-only locator/
  localized-message expectations. This is a collection of passing executions,
  not one 16/16 run.
- Existing real browser evidence is reused for committed instant and multi-line
  transfers, partial custody, transfer refresh/retry, optional putaway toggles,
  blind/location-scoped counts, independent count approval/posting, scanner
  replay/ambiguity, and recoverable stock-load error.

## Final affected technical gates

- Tested source commit: `bfbd9311811b412edaffe4775371f30b4fc8ba1a`.
- `pnpm run typecheck`, `pnpm run test:frontend` (**327/327**),
  `pnpm run architecture:frontend`, `pnpm run architecture:modules`
  (**31 manifests**), `pnpm run database:policy`,
  `pnpm run database:migration-policy` (**340 SQL files**),
  `pnpm run api:contract` (**9 OpenAPI documents; Inventory 61 paths**),
  `pnpm run api:drift` (**64 paths**), and `pnpm run release:gates`
  (**73/73**) passed after the Inventory batch request/response contract was
  added. `pnpm --dir frontend run build` passed with its existing large-chunk
  advisory; the installed Node 24.15.0 emitted the declared-engine mismatch
  against 24.13.0. `dotnet build
  backend/Tests/Integration/IntegrationTests.csproj --configuration Release
  --no-restore` passed with 0 warnings and 0 errors.
- `dotnet build backend/Tests/Integration/IntegrationTests.csproj
  --configuration Release --no-restore`: passed, 0 warnings/errors.
- `pnpm --dir frontend run build`: passed; Vite emitted its existing
  large-chunk advisory.
- `pnpm --dir frontend run typecheck`: passed; `pnpm run test:frontend`: 327/327;
  `node --test frontend/modules/inventory/tests/inventory-slice.test.ts`:
  12/12.
- Frontend architecture boundaries/fixtures and localization passed; module
  manifest/dependency validation passed for 31 manifests; migration policy
  validated 340 SQL files; generated API drift validated 64 paths.
- Disposable cleanup after acceptance left no containers and Docker volume
  count at 71. No shared database, credentials, or RLS policy was changed.

## Acceptance limits

The remaining WP-C gaps are browser permission revocation during a transfer
transition and employee-effort measurements at 1/20/100 lines for receipt,
issue, transfer, and count. Automated interaction counts (one-line receipt 6,
two-line receipt 12, two-line issue 10) and API-inclusive browser elapsed time
are not represented as employee-time evidence. The bounded delivery remains
incomplete while these items remain open.

## 2026-12-14 platform and financial acceptance continuation

Tested worktree baseline: `f635d790534c26e9f41113a63d92d2e8da094e5a`.
The final published source SHA is recorded by the delivery checkpoint.

- Platform lifecycle: `inventory-platform-regression-20261214.trx` passed
  29/29 on a fresh disposable PostgreSQL database after 341 ordered scripts /
  29 manifests and Development Seed. It includes
  `FreshTenantModuleActivationReplaysAfterHostRestartAndHonorsEntitlementRevocation`:
  fresh tenant, Inventory activation/go-live, exact replay after TestServer
  host restart (same operation identity, one attempt/audit), usable
  WarehouseOnly initialization, and denied POS activation after entitlement
  revocation with no ghost operation/state. Core Release passed 103/103.
- Adjustment: `inventory-adjustment-opening-20261214.trx` includes passing
  adjustment approval/cutoff/audit and opening recovery test cases; its first
  valued-opening fixture failed because the chosen Catalog variant was not a
  perpetually valued profile. The corrected independent test passed 1/1 in
  `inventory-valued-opening-20261214.trx`: 4 units × EGP 7.25 = EGP 29.00,
  one stock valuation/fact/journal, expected debit and credit roles/amounts,
  unchanged source lineage, and zero reconciliation residual.
- Real-browser adjustment workflow passed 1/1 on
  `inventory-adjustment-browser-accepted2-20261214`: API-created pending
  adjustment, independent approver approval, actual posting, page reload,
  persisted Posted status, one movement, and independently checked +1
  Available stock. Its two Arabic/English queue screenshots were inspected;
  the initial attempts exposed test-only fixture/status expectation mistakes
  (missing tracked lot, then incorrect 200 expectation for HTTP 201 creation),
  corrected without production-rule changes.
- Frontend navigation access/consistency tests passed 27/27; root and frontend
  TypeScript typecheck passed. ArchitectureTests passed 23/23. API contracts
  validated Platform 66 / Inventory 70 paths; generated API drift validated
  66 paths; migration policy validated 344 SQL files. IntegrationTests and
  API/Worker Release builds are recorded in the current checkpoint.
- These results close INV-05, INV-06, IN02 and IN17 for their bounded stated
  oracles. Closure Ledger remains 82 PASS / 28 PARTIAL; remaining rows,
  approved capacity deferrals, IN29 and human IN35 are not waived.

# 2026-12-14 — Final entitlement race and focused Inventory verification

Tested source commit: `dfbe5eb4821075880e0ffb4843e66c2131f9709a`.

- The focused platform regression initially reproduced a real activation race:
  entitlement version 2 removed Quality while its durable activation was in
  Provisioning, but final persistence previously checked membership only for
  `Active` outcomes and did not compare the operation's captured entitlement
  version. `ModuleLifecycleCommands` now loads the durable expected version and
  validates signature, module membership, and exact version before persisting
  any purchasable activation outcome.
- After the correction, disposable PostgreSQL platform acceptance passed 2/2
  (TRX run `267d57b5-9f0b-42a8-b7f0-d118905479e7`) and 3/3
  (`e2223277-628b-4974-9ab8-ad57f4e0f440`) across two databases, each applying
  342 ordered scripts / 29 module manifests plus Development Seed. Coverage:
  fresh-tenant activation replay after host restart; entitlement revocation
  during final persistence and before completion; stale lease rejection; and
  exactly one concurrent durable activation winner. TRXs:
  `backend/Tests/Integration/TestResults/platform-lifecycle-current-20261214.trx`
  and `platform-lifecycle-followup-20261214.trx`.
- Focused Inventory PostgreSQL acceptance passed 3/3 on disposable runtime
  `inventory-financial-followup-20261214`, TRX run
  `a12c498d-44c1-4219-a242-c2c80c896b40` (342 scripts / 29 manifests + seed):
  independent valued opening (4 × EGP 7.25 = EGP 29.00) reconciled to
  Inventory and Ledger; adjustment creator/approver/post audit identity and
  cutoff/replay; and persisted transfer UOM factor after Catalog conversion
  changed. TRX:
  `backend/Tests/Integration/TestResults/inventory-financial-followup-20261214.trx`.
- Frontend `pnpm run typecheck` passed after current frontend changes.
- The three disposable runner invocations completed their owned cleanup; no
  test-ID container or bind directory remains. These results do not close the
  other PARTIAL ledger rows or human IN35 approval.
