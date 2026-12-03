# P5-SALES-05 — Complete Sales Intelligence backend and product-acceptance evidence

**Date:** 2026-12-03  
**Scope:** Backend only; no frontend source changed.  
**Starting SHA:** `432e53eab36a41c32b97cec8d38a901f272dd181`  
**Acceptance databases:** `todir_sales03r_20261203` (Sales fixture) and `todir_sales05_20261203` (fresh canonical Development Seed; separate runtime/admin roles)  
**Cutoff:** `2026-12-03`

## Delivered

- Added the versioned `sales-intelligence` Analysis definition beside, not instead of, Collections Hygiene v3.
- Added a shared normalized commercial-sales fact contract and owner-controlled source sessions.
- Invoicing reads finalized receivable invoices only, with direct/Sales/Projects/Service classification and POS-source exclusion to prevent named POS invoice duplication.
- POS reads only completed checkout/sale/accounting rows and completed returns; drafts, failed checkouts, recovery states, refunds and credit-note documents are not additional revenue facts.
- Analysis combines source facts with decimal arithmetic, separate currencies, branch narrowing, deterministic canonical evidence identities, mandatory evidence reservation, bounded sampling and a hard 500-row publication fence.
- Recommendations are policy-disabled by default; when explicitly enabled for a test run, every emitted recommendation has an evidence reference that resolves through the persisted evidence identity contract.
- Collections requests without a code remain routed to Collections Hygiene v3 and its existing tests/contracts.

## Current closure decision

The Sales backend correction is verified for the executable fixture and clean Collections regression, but this mission is **NOT COMPLETE** overall. Product/finance/security owner approvals remain open, one generic API rate-limit test is red outside Sales (`401` instead of its expected `429`), and rerunning `--seed development` against an already-populated immutable fixture fails at `invoicing.finalized_immutable`; migration-only verification passes. These are recorded as explicit limitations rather than hidden by changing policy, formulas, or expected financial values.

## P5-SALES-03R correction audit

| Finding | Classification | Resolution |
|---|---|---|
| Null Invoicing source was treated as `ConfirmedDirect` | BLOCKER — corrected | Null/unknown source is now `UnknownLegacyOrigin`; explicit `direct` remains `ConfirmedDirect`. |
| AnalysisWorker omitted Invoicing/POS owner capabilities | BLOCKER — corrected | The worker now registers the dependency-complete owner module composition and publishes real source facts. |
| Stored branch scope was not reused on result/evidence/recommendation/cancel/review reads | BLOCKER — corrected | Persisted `BranchId` is now passed into every authorization check. |
| Completed POS returns used session date rather than original sale date | BLOCKER — corrected | Return extraction now filters/keysets on the original completed sale date. |
| Invoicing returned a disposed read-session connection | BLOCKER — corrected | The RepeatableRead session now owns its connection lifetime. |
| Malformed source page completion/cursor shape was not fail-closed | BLOCKER — corrected | Incomplete pages require a cursor; complete pages cannot carry one; duplicate identity amount mismatches are suppressed/warned. |
| P5-SALES-02R1 exact finalized-receivable denominator and amount-reconciliation contract is broader than the delivered compact source DTO | OWNER DECISION REQUIRED | The runtime proves independent source page completeness and fixture reconciliation, but does not invent a denominator/reconciliation field that the current public result contract does not expose. |
| Finance date basis/net correction semantics, Product materiality, Service multi-charge lineage and owner permission freeze | OWNER DECISION REQUIRED | Preserved as explicit limitations; no financial policy was invented. |

## P5-SALES-04 independent review correction audit

| Finding | Classification | Resolution |
|---|---|---|
| Cursor sequence was hardcoded to zero and could collide for multi-line documents | BLOCKER — corrected | Invoicing and POS cursors now carry the actual line sequence and stable line identity; foreign-session cursors are rejected. |
| Result exposed EGP-only scalar fields | BLOCKER — corrected | Added currency-separated summaries, stable dimensions, explicit completeness, date basis and normalized current/comparison boundaries. |
| Arbitrary ranges used an invalid prior-period shape | BLOCKER — corrected | Comparison period now has the same inclusive day length and is persisted as half-open boundaries. |
| Explicit `direct` invoices were excluded | BLOCKER — corrected | All finalized non-POS receivable invoices are read; unknown legacy origin remains conservative and visible. |
| Page completion was treated as population completeness | BLOCKER — corrected | Page completion and population-boundary proof are separate; missing durable marker/denominator yields `PartialWithWarnings`. |
| Current/previous coverage was merged by display name | BLOCKER — corrected | Coverage keys preserve SourceId and Current/Previous period independently. |
| PostgreSQL transaction snapshot was exposed as a durable watermark | BLOCKER — corrected | Session identity, transaction snapshot provenance and durable change marker are distinct; watermark availability is false when no owner marker exists. |
| Duplicate identity conflicts were suppressed while coverage remained complete | BLOCKER — corrected | Conflicting amount/currency identities fail closed with `analysis.sales_duplicate_identity_conflict`. |
| Unsupported party filters were silently ignored | BLOCKER — corrected | Non-empty `PartyIds` are rejected with `analysis.sales_party_filter_unsupported`. |
| Credit/debit correction signs could be misread | BLOCKER — corrected | Credit-note discounts and correction facts use explicit signed semantics while preserving source gross/document facts. |
| Non-positive comparison baselines could produce misleading percentages | BLOCKER — corrected | Percentage is null and a warning is emitted for zero/negative baselines. |
| Durable source marker, Projects/Service owner sources and atomic cross-source snapshot are absent | OWNER DECISION / SAFE LIMITATION | No capability was invented; the backend publishes safe partial results, suppresses recommendations and records the missing contract. |
| Historical FX/materiality policy and Service multi-charge identity remain undecided | OWNER DECISION REQUIRED | Currency separation and no recommendation enablement are retained until owners approve policy. |

P5-SALES-03 explicitly includes anonymous completed POS cash as a separate `AnonymousPos` channel in the multi-channel oracle. It is not a finalized receivable invoice and cannot duplicate a POS-origin invoice; this is distinct from the finalized-receivable-only P5-SALES-02R1 population rule.

## Independent oracle

The deterministic unit oracle includes:

| Fact | Amount | Expected treatment |
|---|---:|---|
| Finalized direct receivable invoice | 1,000 EGP | Included once |
| Anonymous completed POS cash sale | 500 EGP | Included once |
| Named completed POS sale | 800 EGP | Included once |
| Invoice representing the named POS sale | 800 EGP | Excluded as POS source duplicate |
| Completed POS return | -100 EGP | Included once |
| Failed POS checkout | 400 EGP | Excluded |
| **Confirmed net commercial sales** | **2,200 EGP** | **PASS** |

The evidence-boundary fixture uses more than 500 high-value overdue facts plus smaller partially-settled candidates and overlapping rules. It publishes exactly 500 evidence rows, reserves every selected recommendation identity before sampling, and produces deterministic selection/evidence identities. The real persisted run `01a23d50-4b68-7a76-9902-a3275befe5ab` emitted five recommendations, one persisted return evidence row and zero unresolved references.

## Verification executed

- `dotnet test backend/Tests/Modules/Analysis/AnalysisTests.csproj --no-restore --configuration Release` — **26/26 PASS**, including deterministic currency/period/duplicate/filter tests, mandatory evidence reservation and real PostgreSQL cursor/session coverage.
- `dotnet test backend/Tests/Modules/Invoicing/InvoicingTests.csproj --no-restore` — **18/18 PASS**.
- `dotnet test backend/Tests/Modules/POS/POSTests.csproj --no-restore` — **32/32 PASS**.
- `dotnet test backend/Tests/Modules/Subledger/SubledgerTests.csproj --no-restore --configuration Release --filter 'FullyQualifiedName~SubledgerCollectionsAnalysisConsistencyTests'` — **1/1 PASS** for the Collections compatibility snapshot gate. The two requested latency regressions were rerun twice against the same disposable seeded runtime and remain **2/2 FAIL** with actual suggestion counts `0` versus expected `3`/`1`; the latency test and Subledger source files are byte-for-byte unchanged from starting SHA `432e53eab36a41c32b97cec8d38a901f272dd181`, so this is a controlled external baseline defect, not a Sales change. The broader Subledger suite remains **40/42**; no unrelated Subledger code was modified.
- `dotnet test backend/Tests/Security/SecurityTests.csproj --no-restore` — **7/7 PASS** for tenant/RLS, organization scope and role boundaries.
- `dotnet test backend/Tests/Integration/IntegrationTests.csproj --no-restore --configuration Release --filter 'FullyQualifiedName~SalesPostgresIntegrationTests'` — **1/1 PASS** for Sales tenant-scoped seed and forced-RLS inventory.
- `dotnet test backend/Tests/Integration/IntegrationTests.csproj --no-restore --configuration Release --filter 'FullyQualifiedName~SalesIdentityAuthorizationAcceptanceTests'` — **1/1 PASS** for real Sales-owner authentication and isolated order authorization/fulfillment.
- `dotnet test backend/Tests/Architecture/ArchitectureTests.csproj --no-restore` — **23/23 PASS**.
- `dotnet test backend/Tests/SeedData/SeedDataTests.csproj --no-restore --filter 'FullyQualifiedName~DevelopmentSeedRunsTwiceOnFreshDatabaseWithForcedRls'` — **1/1 PASS**.
- `dotnet test backend/Tests/Integration/IntegrationTests.csproj --no-restore --configuration Release --filter 'FullyQualifiedName~ApiCompositionTests'` — **4/5 PASS** with the required seeded database/password: OpenAPI, composition, POS and Banking pass; the generic rate-limit fixture returns `401` before rate limiting and therefore does not reach its expected `429` assertion.
- `dotnet build backend/Backend.sln --configuration Release --no-restore` — **0 warnings, 0 errors**.
- `dotnet format whitespace backend/Backend.sln --verify-no-changes --no-restore` — **PASS**.
- `dotnet test backend/Tests/Architecture/ArchitectureTests.csproj --no-restore` — **23/23 PASS** after the owner-persistence path correction.
- `git diff --check` — **PASS**.
- Real API + AnalysisWorker Sales run `01a23d50-b59c-74d7-8073-659297532978` completed with **2,200 EGP**, six persisted evidence rows and zero recommendations for the full comparisonless range; source coverage was complete. One-day comparison run `01a23d50-4b68-7a76-9902-a3275befe5ab` completed with five persisted recommendations and zero unresolved evidence references.
- Branch-scoped real run `01a23cf4-f5f8-7de0-b57f-79e85a48e978` using branch `a6bee03b-acdc-6656-935c-3c88a5d90e61` also completed with **2,200 EGP** and the same independent channel split, proving branch narrowing does not widen or drop the selected branch population.
- Real API + AnalysisWorker Collections run `01a23d52-12a5-79fb-9f66-342a03020a8d` on the fresh disposable database completed with the exact **622,815 / 30,550 / 592,265 EGP** oracle, **39** evidence, **35** recommendations and **0** unresolved references. Direct SQL verification returned one result, 39 evidence rows, 35 recommendation rows and zero unresolved references.
- PostgreSQL recovery used WAL recovery on the existing container and a separate disposable database; no volume deletion, RLS weakening or business-data reset was used. API and worker readiness returned `200`.
- GitHub Actions run [47153339248](https://github.com/ahmedAbdelal96/todir-erp/actions/runs/47153339248) was inspected as requested and was **Cancelled** after `30m 22s` by the repository-validation 30-minute limit; generic CI is not treated as a substitute for the dedicated Sales evidence below.

## Explicit limitations

- The current implementation does not claim atomic consistency across the independent POS and Invoicing snapshots; transaction snapshot identity is provenance only, and durable watermarks are unavailable from the current owner contracts.
- Projects and Service source capabilities are not registered, so those channels are explicitly unavailable rather than falsely complete.
- `PartyIds` is not supported by the current source contract and is rejected rather than ignored.
- Service multi-charge lineage remains bounded by the existing source tuple contract; ambiguous or unsupported lineage must remain excluded/warned rather than inferred.
- Full POS payment-mix analytics are not revenue metrics; payment data is intentionally not added to the sales amount calculation in this delivery.
- Migration-only verification re-applied/verified **315 ordered platform scripts from 29 module manifests** with exit code 0. A second `--seed development` against the populated fixture was not treated as a fresh-seed proof because the immutable finalized-invoice guard rejected an attempted seed update; the fresh seed and real Collections run above remain the accepted oracle.

## Runtime Sales oracle

The real fixture contains a 1,000 EGP direct invoice, +100 debit correction, -100 credit correction, 800 EGP named POS, 500 EGP anonymous POS, an 800 EGP named POS invoice excluded from Invoicing, a completed -100 EGP POS return, and a failed checkout. The persisted result is **2,200 EGP**. The comparison run emitted five recommendations (`SALES_DECLINE`, `CHANNEL_DECLINE`, `CUSTOMER_DECLINE`, `PRODUCT_DECLINE`, `BRANCH_DECLINE`), each resolving through the single persisted return evidence identity. The hard evidence bound remains 500 rows; the deterministic skew fixture retains lower-value mandatory evidence under that bound.

## P5-SALES-04 API readiness boundary

For the real Sales run, the additive result boundary is: request `code`, `legalEntityId`, `fromDate`, `toDate`, `pageSize`, and `dateBasis`; response `currencySummaries`, stable `dimensions`, `coverage` by source and period, explicit `completeness`, normalized current/comparison boundaries, `sourceMetadata`, warnings, evidence and recommendation resources. The frontend must consume these values and must not calculate totals, source completeness, duplicate exclusion or recommendation eligibility.

Backend status is **NOT COMPLETE** for the full P5-SALES-05 acceptance gate. The executable Sales backend evidence is ready for owner review, but no frontend implementation is authorized until the listed owner decisions and final gate limitations are closed. No frontend code changed.

## Discrepancy classification and remaining decisions

| Finding | Classification | Resolution / remaining action |
|---|---|---|
| Combined evidence selection could omit lower-value rule matches | BLOCKER — corrected | Rule-local recommendation selection, canonical mandatory reservation, deduplication and deterministic fill now precede the hard 500-row fence. |
| POS PostingDate source is not owned/proven | OWNER DECISION REQUIRED | Default remains DocumentDate; PostingDate is fail-closed `NotReady` rather than inferred. |
| Projects/Service source facts are represented by the finalized Invoicing owner population, not duplicate module reads | NON-BLOCKING design boundary | No duplicate financial truth was added; owner must approve finalized source completeness and Service multi-charge identity. |
| Generic API rate-limit fixture expects 429 from an unauthenticated request | NON-BLOCKING external gate | 4/5 API composition tests pass; fix or explicitly waive the unrelated fixture before claiming complete repository acceptance. |
| `--seed development` rerun on populated immutable fixture | NON-BLOCKING environment limitation | Fresh template0 seed passed; use a fresh disposable DB for seed acceptance, and migration-only verification passed on the populated runtime DB. |
| Finance, Product and Security policy approvals | OWNER DECISION REQUIRED | No approval was invented; recommendation policy is explicit/configurable and disabled by default unless enabled for acceptance. |

## P5-SALES-05 resume evidence — superseding the earlier run identifiers above

The branch was at `23bbbf76d50d9ffc5ed338159baf0d168b032dbe` when this resume started; the contractual mission baseline remains `46036a1fd446edd2f1bfafa644878998bed6a67e`. The following proof was captured after the backend correction and is the current evidence for handoff:

| Check | Result |
|---|---|
| Sales full-range API + AnalysisWorker | Run `01a23db8-4b9e-71e9-8762-1ae36ca75c91`, definition 3, **2,200 EGP**, 6 evidence rows, 0 unresolved references. |
| Sales comparison API + AnalysisWorker | Run `01a23db8-a2be-758b-a753-5f91cefd69e9`, 7 recommendations, period-qualified current/previous evidence, 0 unresolved persisted references by SQL. |
| Independent skewed selection regression | 600 high-value current facts plus smaller comparison/customer facts; 500 evidence rows, both periods retained, deterministic admission, all recommendation references resolved. |
| Missing source / NotReady regression | 2 new analyzer tests pass; recognized required registry is `invoicing.finalized-receivable` + `pos.completed-sales`. |
| Collections v3 clean seed | New disposable `todir_sales05_resume_clean_20261203`; run `01a23dbb-dc5a-76c9-bebc-2b6e44cc49b8`: **622,815 / 30,550 / 592,265 EGP**, 39 evidence, 35 recommendations; direct SQL unresolved count 0. |
| Seed idempotency | `DevelopmentSeedRunsTwiceOnFreshDatabaseWithForcedRls` 1/1; 315 canonical scripts applied/verified. |
| API rate limit | Corrected test uses anonymous webhook requests; focused test 1/1, including 429 and Retry-After. Authorization was not weakened. |
| Subledger baseline comparison | Detached baseline `46036a1f` and final candidate both reproduce 2/2 latency failures: actual 0 versus expected 3/1 across 8 warmups; no Subledger files changed. |
| Current status | **NOT COMPLETE** pending the requested 1k/10k/20k/50k/max Sales performance matrix, complete F01–F50 record, and final checksum/push verification. CI run `47185638925` was inspected and cancelled at the repository-validation execution limit. |

The PostgreSQL recovery and runtime runs used disposable databases and separate runtime/admin credentials. No volume deletion, RLS weakening, frontend implementation or new analytical capability was performed.

## P5-SALES-05 final rerun after bounded-fingerprint correction — 2026-12-03

The final Release runtime rerun completed on the real API, AnalysisWorker and PostgreSQL path:

| Run | Result |
|---|---|
| Sales comparison `01a23dca-c620-747a-9b73-ad846c6bf8ac` | Definition 3, -100 EGP comparison movement, 6 evidence rows, 7 recommendations, 0 unresolved references, policy fingerprint `dbfff8c1c2e0e88b4d153be6581b6469b0004a4d051695fb2f16f16b14e2e019` |
| Sales full-range `01a23dd3-2f1d-70fc-9b43-44a09880be74` | Definition 3, **2,200 EGP**, 6 evidence rows, 0 recommendations, 0 unresolved references, completeness `Complete` |
| Collections `01a23dcb-07b4-78d7-b39a-d5373ec00fe9` | Exact 622,815 / 30,550 / 592,265 EGP, 39 evidence, 35 recommendations; direct SQL unresolved count 0 |

The source metadata correction exposes a bounded population fingerprint and leaves `DurableChangeMarker` null because the existing count/max timestamp/row-version combination is not owner-proven as a durable change marker. The requested Sales-specific 1k/10k/20k/50k/max matrix and complete F01–F50 runtime record remain open; the existing P4 Collections matrix is not substituted. Overall status remains **NOT COMPLETE**.
