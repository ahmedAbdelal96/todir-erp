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

The Sales backend correction is verified for the executable fixture and clean Collections regression, but this mission is **NOT COMPLETE** overall. Product/finance/security owner approvals remain open, and rerunning `--seed development` against an already-populated immutable fixture fails at `invoicing.finalized_immutable`; migration-only verification passes. The API composition suite is green when run with its required seeded-runtime password. These are recorded as explicit limitations rather than hidden by changing policy, formulas, or expected financial values.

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
- `dotnet test backend/Tests/Integration/IntegrationTests.csproj --no-restore --configuration Release --filter 'FullyQualifiedName~ApiCompositionTests'` — **5/5 PASS** on a disposable seeded database with the required `SEED_DEFAULT_PASSWORD`; OpenAPI, composition, rate-limit, POS and Banking all pass.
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
| Generic API rate-limit fixture required the seeded-runtime password during the first rerun | NON-BLOCKING environment correction | Re-executed with the required seed password on a disposable database; `ApiCompositionTests` now pass 5/5 without weakening authorization. |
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

## P5-SALES-05 final execution closure — 2026-12-04

The latest backend correction is verified after the final source change. Completeness distinguishes population-boundary proof from durable freshness: a fresh immutable RepeatableRead session may be `Complete` when mandatory source populations and reconciliations pass, while `DurableChangeMarker` remains null, `WatermarkAvailable=false`, and the result discloses that no durable change-detection claim is made. Missing required source capability is `NotReady` and has precedence over a misleading empty Complete result. Recommendation policy is snapshotted at execution start, fingerprinted, explicit per currency/rule, and an explicit namespace suppresses unrelated currency fallback. Candidate priority is High, then Medium, then Low.

| Gate | Result |
|---|---|
| Sales API + AnalysisWorker canonical fixture | `01a23e3d-29dc-7047-ae4b-ab2795454247`: `Completed`, net Sales `2,200 EGP`, 6 evidence, 0 recommendations for the comparisonless range, unresolved 0. |
| Collections v3 canonical Development Seed | `01a23e3d-6d8c-7a17-b718-668b3935842b`: `Completed`, gross open/due/overdue debit `622,815 EGP`, open credit `30,550 EGP`, signed net open/due `592,265 EGP`, 39 evidence, 35 recommendations, unresolved 0. |
| Sales performance matrix | Real PostgreSQL/API/Worker at 1k/10k/20k/50k/100k: all `Completed`; 500 evidence and 0 unresolved references at every size. Artifact: `artifacts/performance/sales-analysis/20261204011849_432a1dcb/sales-analysis-performance-20261204011849_432a1dcb.json`. |
| Cancellation/concurrency | Real 1k control with worker concurrency 2: first run `Completed`, second `Cancelled`, cancel HTTP `202`. |
| Focused backend tests | `CommercialSalesAnalyzerTests` 11/11; `AnalysisPostgresIntegrationTests` 13/13. |
| F01–F50 | Full execution record added at [sales-f01-f50-execution.md](sales-f01-f50-execution.md); owner-dependent rows remain explicitly deferred. |

The matrix separately measured source query plan, extraction, aggregation, selection, evidence reservation/sampling, publication, API acknowledgement, worker CPU/memory, cancellation and concurrency. It is a local bounded-runtime measurement, not production-capacity certification. The two unchanged Subledger latency regressions remain an external baseline failure: actual suggestion counts `0` versus expected `3`/`1` on detached and final candidates; no Subledger file was modified.

### Final discrepancy classification

| Discrepancy | Classification | Resolution |
|---|---|---|
| Completeness required a durable watermark even when immutable population/reconciliation was proven | BLOCKER — corrected | Population status is boundary/reconciliation based; durable marker availability is separate and disclosed. |
| Global policy could fall back across an explicitly configured currency namespace | BLOCKER — corrected | Explicit per-currency/rule policies are isolated; missing currency/rule suppresses only that rule. |
| Rule ordering was lexical rather than approved priority | BLOCKER — corrected | High > Medium > Low is explicit and deterministic. |
| Required source registry could silently omit recognized sources | BLOCKER — corrected | Missing capability registry is `NotReady`; required-source warnings are persisted. |
| Service multi-charge identity remains WorkOrder-scoped | OWNER DECISION REQUIRED | Financial mutation and unsupported attribution are not invented; F44/F45 remain deferred. |
| F01–F50 owner-policy fixtures | OWNER DECISION REQUIRED / DEFERRED | Each row records expected, actual, status and evidence; no owner approval is fabricated. |
| Subledger latency regressions | NON-BLOCKING external baseline | Reproduced on detached baseline and final candidate; no Subledger changes. |

Overall backend mission status remains **NOT COMPLETE** because owner decisions and the external Subledger baseline failures remain outside the Sales correction boundary. No frontend source changed, no P4 work started, and `MODULE COMPLETE` is not authorized.

## Final acceptance gate rerun — 2026-12-04

The remaining runtime gates were rerun after restoring the approved disposable-cluster `erp_app` password and using separate runtime/admin connections:

- `SalesIdentityAuthorizationAcceptanceTests`: **1/1 PASS** on a cloned disposable PostgreSQL database; real Sales-owner login, tenant/entity scope, order read, confirmation and fulfillment all passed. The earlier 500 was traced to the test container's stale `erp_app` role password, not application behavior.
- `ApiCompositionTests`: **5/5 PASS** on a cloned disposable PostgreSQL database with `SEED_DEFAULT_PASSWORD=TodirDev2026!`; OpenAPI, composition, rate-limit/Retry-After, POS and Banking gates passed.
- `dotnet format whitespace backend/Backend.sln --verify-no-changes --no-restore`: **PASS**.
- `manifest.json`: valid JSON; `CHECKSUMS.sha256`: **107 entries verified** after the final documentation changes.

## P5-SALES-05 targeted backend release closure — 2026-12-04

Starting SHA: `6a3236bace369d021183087095dc914090d86260`. The correction keeps the backend-only scope and preserves concurrent frontend worktree changes.

The definition-scoped permission correction is implemented. Sales API run creation, own-run/history, result, evidence, recommendation, review and cancel checks resolve the persisted definition code to `analysis.sales-intelligence.*` permissions; Collections continues to use its generic compatibility permissions. A real API/Worker run revoked each Sales read permission in turn and returned 403, then restored the permission before the disposable database was removed. Seed roles and the Analysis manifest now expose the scoped permission set.

## Local recovery superseding runtime note — 2026-12-04

The local Docker/PostgreSQL environment was recovered without resetting the existing volume. A fresh template0 migration/seed completed 315/315 canonical scripts. Rebuilt PostgreSQL Analysis tests passed 37/37 including F49. Real local API + AnalysisWorker runs produced the exact Sales `2,200 EGP` oracle and Collections v3 `622,815 / 30,550 / 592,265 EGP` oracle with 6/39 evidence, 0/35 unresolved references, and real Sales permission revocation probes returning 403. Real frontend Playwright passed 3/3 against Vite/API/Worker/PostgreSQL with Arabic desktop, English desktop, Arabic 390px mobile and secondary-entity isolation evidence. The high-cardinality follow-up reached 1k/10k/20k publication phases but did not produce a complete fresh report under the host’s approximately 492MB free-disk limit; no new performance pass or production-capacity claim is made.

Privacy-safe historical identity is implemented from the immutable Invoicing party snapshot. Missing display evidence keeps net/gross/tax/discount amounts and evidence rows but suppresses customer-specific recommendation emission. The new executable assertions cover independent discount/tax/gross values, missing customer labels, and F49 snapshot isolation. PostgreSQL F49 inserted and finalized a document after a RepeatableRead session began; the old session excluded it.

The final real-stack runtime artifact is `artifacts/analysis-acceptance/sales-runtime/20261204020259_c032a97c`: Sales run `01a23e5c-cc50-73a8-905c-5471ebc34333` completed at 2,200 EGP with 6 evidence, 0 recommendations and 0 unresolved references; the Collections run `01a23e5d-1ae8-7fe6-9db0-8362791502c8` retained 622,815 / 30,550 / 592,265 EGP, 39 evidence, 35 recommendations and 0 unresolved references. The same artifact contains actual 403 permission-revocation results for run/result/evidence/recommendation endpoints.

The prior completed 1k/10k/20k/50k/100k artifact remains bounded historical evidence. A calibrated 50k/100k rerun completed the 50k phase, but the 100k phase reached extraction, aggregation, selection and evidence before local PostgreSQL became unresponsive and worker lease/publication operations timed out. It is recorded as a local operating-envelope failure, not a pass and not a production-capacity claim. The performance harness now distinguishes generated invoice documents from actual invoice/POS documents, lines and facts, and records period bounds.

Remaining release blockers are the unchanged external Subledger latency regressions (2/2, actual suggestions 0 versus expected 3/1) and independent owner approvals for durable source watermark/denominator, historical FX, concentration/materiality policy, and Service multi-charge workflow. No financial formula or public API was changed; no frontend code was changed; P4 and MODULE COMPLETE remain unauthorized.

The final status remains **NOT COMPLETE** only for explicit Finance/Product/Security/Invoicing/Service owner decisions and the unchanged Subledger latency baseline (`2/2` failures, actual suggestions `0` versus expected `3/1`).

### Post-change gate record — 2026-12-04

After the definition-scoped history filter and executable financial assertions were added, `CommercialSalesAnalyzerTests` passed **15/15**, Invoicing **18/18**, POS **32/32**, Sales **2/2**, Architecture **23/23**, and the Release solution build completed with **0 warnings and 0 errors**. The PostgreSQL-backed security suite was not rerun because Docker/PostgreSQL stopped responding after the calibrated 100k workload; this is an environment gate, not a product pass, and no volume, RLS policy or credential bypass was used. The manifest remained valid and all **107** documentation checksums passed after this record.
