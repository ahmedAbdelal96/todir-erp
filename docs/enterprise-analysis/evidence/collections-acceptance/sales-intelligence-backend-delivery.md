# P5-SALES-04 — Backend truth, runtime and acceptance evidence

**Date:** 2026-12-03  
**Scope:** Backend only; no frontend source changed.  
**Starting SHA:** `55a76289b904b4b4832a04e73282b2a0c8551f00`  
**Acceptance databases:** `todir_sales03r_20261203` (Sales fixture) and `todir_sales04_collections_20261203` (fresh canonical Development Seed; separate runtime/admin roles)  
**Cutoff:** `2026-12-03`

## Delivered

- Added the versioned `sales-intelligence` Analysis definition beside, not instead of, Collections Hygiene v3.
- Added a shared normalized commercial-sales fact contract and owner-controlled source sessions.
- Invoicing reads finalized receivable invoices only, with direct/Sales/Projects/Service classification and POS-source exclusion to prevent named POS invoice duplication.
- POS reads only completed checkout/sale/accounting rows and completed returns; drafts, failed checkouts, recovery states, refunds and credit-note documents are not additional revenue facts.
- Analysis combines source facts with decimal arithmetic, separate currencies, branch narrowing, deterministic canonical evidence identities, mandatory evidence reservation, bounded sampling and a hard 500-row publication fence.
- Recommendations are policy-disabled by default; when explicitly enabled for a test run, every emitted recommendation has an evidence reference that resolves through the persisted evidence identity contract.
- Collections requests without a code remain routed to Collections Hygiene v3 and its existing tests/contracts.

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

The evidence-boundary fixture uses 700 high-value sale facts plus a smaller return recommendation. It publishes exactly 500 evidence rows, reserves the return evidence before sampling, and produces the same evidence/recommendation identities on two runs.

## Verification executed

- `dotnet test backend/Tests/Modules/Analysis/AnalysisTests.csproj --no-restore` — **25/25 PASS**, including deterministic currency/period/duplicate/filter tests and real PostgreSQL cursor/session coverage.
- `dotnet test backend/Tests/Modules/Invoicing/InvoicingTests.csproj --no-restore` — **18/18 PASS**.
- `dotnet test backend/Tests/Modules/POS/POSTests.csproj --no-restore` — **32/32 PASS**.
- `dotnet test backend/Tests/Modules/Subledger/SubledgerTests.csproj --no-restore --filter 'FullyQualifiedName~SubledgerCollectionsAnalysisConsistencyTests'` — **1/1 PASS** for the Collections compatibility snapshot gate. The broader Subledger suite was **40/42** on a fresh disposable migrated/seeded database; the two remaining failures are pre-existing latency-fixture assertions (`AgingLatencySeparatesCurrentHistoricalAndNormalPartyWork` and `AutoApplySuggestionLatencyStaysBoundedForLargeParties`) and are outside the Sales contract/readiness scope.
- `dotnet test backend/Tests/Security/SecurityTests.csproj --no-restore` — **7/7 PASS** for tenant/RLS, organization scope and role boundaries.
- `dotnet test backend/Tests/Architecture/ArchitectureTests.csproj --no-restore` — **23/23 PASS**.
- `dotnet test backend/Tests/SeedData/SeedDataTests.csproj --no-restore --filter 'FullyQualifiedName~DevelopmentSeedRunsTwiceOnFreshDatabaseWithForcedRls'` — **1/1 PASS**.
- `dotnet test backend/Tests/Integration/IntegrationTests.csproj --no-restore --filter 'ApiCompositionTests'` — **4/4 PASS** for API composition/OpenAPI/POS/Banking gates (executed as four named tests with the seeded disposable database).
- `dotnet build backend/Backend.sln --configuration Release --no-restore` — **0 warnings, 0 errors**.
- `dotnet format whitespace backend/Backend.sln --verify-no-changes --no-restore` — **PASS**.
- `dotnet test backend/Tests/Architecture/ArchitectureTests.csproj --no-restore` — **23/23 PASS** after the owner-persistence path correction.
- `git diff --check` — **PASS**.
- Real API + AnalysisWorker Sales run `01a23d15-4e69-7667-8b20-ec74c441d37f` completed with **2,200 EGP**, six persisted evidence rows, and zero recommendations because the current owner sources do not prove a durable population boundary/watermark. The result correctly reported `PartialWithWarnings`, separate AnonymousPos/NamedPos/UnknownLegacyOrigin contributions, and source metadata with no durable marker.
- Branch-scoped real run `01a23cf4-f5f8-7de0-b57f-79e85a48e978` using branch `a6bee03b-acdc-6656-935c-3c88a5d90e61` also completed with **2,200 EGP** and the same independent channel split, proving branch narrowing does not widen or drop the selected branch population.
- Real API + AnalysisWorker Collections run `01a23d1b-2b81-70ca-a6d0-7b055f2eeb7f` on the fresh disposable database completed with the exact **622,815 / 30,550 / 592,265 EGP** oracle, **39** evidence, **35** recommendations and **0** unresolved references. Direct SQL verification returned one result, 39 evidence rows, 35 recommendation rows, 35 referenced evidence IDs and zero unresolved references.
- PostgreSQL recovery used WAL recovery on the existing container and a separate disposable database; no volume deletion, RLS weakening or business-data reset was used. API and worker readiness returned `200`.
- GitHub Actions run [47163518103](https://github.com/ahmedAbdelal96/todir-erp/actions/runs/47163518103) was inspected as requested and was **Cancelled** after the 30-minute repository-validation limit; generic CI is not treated as a substitute for the dedicated Sales evidence below.

## Explicit limitations

- The current implementation does not claim atomic consistency across the independent POS and Invoicing snapshots; transaction snapshot identity is provenance only, and durable watermarks are unavailable from the current owner contracts.
- Projects and Service source capabilities are not registered, so those channels are explicitly unavailable rather than falsely complete.
- `PartyIds` is not supported by the current source contract and is rejected rather than ignored.
- Service multi-charge lineage remains bounded by the existing source tuple contract; ambiguous or unsupported lineage must remain excluded/warned rather than inferred.
- Full POS payment-mix analytics are not revenue metrics; payment data is intentionally not added to the sales amount calculation in this delivery.
- Development Seed Collections v3 has been rechecked after the final source change; documentation/checksum refresh is part of this final commit.

## Runtime Sales oracle

The real fixture contains a 1,000 EGP direct invoice, +100 debit correction, -100 credit correction, 800 EGP named POS, 500 EGP anonymous POS, an 800 EGP named POS invoice excluded from Invoicing, a completed -100 EGP POS return, and a failed checkout. The persisted result is **2,200 EGP**. Recommendation evidence uses canonical `sourceType|sourceItemId` identities; the two emitted return-review recommendations both resolve to persisted evidence. The hard evidence bound remains 500 rows; the deterministic unit stress fixture retains the selected lower-value recommendation under that bound.

## P5-SALES-04 API readiness boundary

For the real Sales run, the additive result boundary is: request `code`, `legalEntityId`, `fromDate`, `toDate`, `pageSize`, and `dateBasis`; response `currencySummaries`, stable `dimensions`, `coverage` by source and period, explicit `completeness`, normalized current/comparison boundaries, `sourceMetadata`, warnings, evidence and recommendation resources. The frontend must consume these values and must not calculate totals, source completeness, duplicate exclusion or recommendation eligibility.

Backend status is **READY FOR OWNER APPROVAL AND FRONTEND HANDOFF**. This is not `MODULE COMPLETE`, frontend acceptance, P4 authorization or a claim of production capacity. No frontend code changed.
