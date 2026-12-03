# P5-SALES-03 — Backend Delivery Evidence

**Date:** 2026-12-03  
**Scope:** Backend only; no frontend source changed.  
**Starting SHA:** `647dea91d6c1e12377d1dc0bd0e9fc1bf8f03c1e`  
**Acceptance database:** `todir_sales03r_20261203` (canonical migrations/Development Seed, separate runtime/admin roles)  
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

- `dotnet test backend/Tests/Modules/Analysis/AnalysisTests.csproj --no-restore` — **21/21 PASS**, including 9 unit and 12 PostgreSQL integration/publication tests.
- `dotnet test backend/Tests/Modules/Invoicing/InvoicingTests.csproj --no-restore` — **18/18 PASS**.
- `dotnet test backend/Tests/Modules/POS/POSTests.csproj --no-restore` — **32/32 PASS**.
- `dotnet test backend/Tests/Modules/Subledger/SubledgerTests.csproj --no-restore --filter 'FullyQualifiedName~SubledgerCollectionsAnalysisConsistencyTests'` — **1/1 PASS**.
- `dotnet test backend/Tests/Security/SecurityTests.csproj --no-restore` — **7/7 PASS** for tenant/RLS, organization scope and role boundaries.
- `dotnet test backend/Tests/Architecture/ArchitectureTests.csproj --no-restore` — **23/23 PASS**.
- `dotnet test backend/Tests/SeedData/SeedDataTests.csproj --no-restore --filter 'FullyQualifiedName~DevelopmentSeedRunsTwiceOnFreshDatabaseWithForcedRls'` — **1/1 PASS**.
- `dotnet test backend/Tests/Integration/IntegrationTests.csproj --no-restore --filter 'ApiCompositionTests'` — **4/4 PASS** for API composition/OpenAPI/POS/Banking gates.
- `dotnet build backend/Backend.sln --configuration Release --no-restore` — **0 warnings, 0 errors**.
- `dotnet format whitespace backend/Backend.sln --verify-no-changes --no-restore` — **PASS**.
- `dotnet test backend/Tests/Architecture/ArchitectureTests.csproj --no-restore` — **23/23 PASS** after the owner-persistence path correction.
- `git diff --check` — **PASS**.
- Real API + AnalysisWorker Sales run `01a23ce7-3b80-78b7-9676-5df5b9bc99ac` completed with **2,200 EGP**, Invoicing **3/3** and POS **3/3** complete source coverage, **6** evidence rows, **2** recommendations and **0** unresolved references. The disabled-recommendation run `01a23ce6-a7cf-7c8f-bac8-a046c5415e44` completed with zero recommendations.
- Branch-scoped real run `01a23cf4-f5f8-7de0-b57f-79e85a48e978` using branch `a6bee03b-acdc-6656-935c-3c88a5d90e61` also completed with **2,200 EGP** and the same independent channel split, proving branch narrowing does not widen or drop the selected branch population.
- Real API + AnalysisWorker Collections run `01a23ce7-9a6a-78b1-81f1-7aaf56e9465b` completed with the exact **622,815 / 30,550 / 592,265 EGP** oracle, **39** evidence, **35** recommendations and **0** unresolved references.
- PostgreSQL recovery used WAL recovery on the existing container and a separate disposable database; no volume deletion, RLS weakening or business-data reset was used. API and worker readiness returned `200`.
- GitHub Actions [47153339248](https://github.com/ahmedAbdelal96/todir-erp/actions/runs/47153339248) was inspected and was **Cancelled** at the 30-minute limit; it is not treated as dedicated acceptance evidence.

## Explicit limitations

- The current implementation does not claim atomic consistency across the independent POS and Invoicing snapshots; source watermarks are retained separately.
- Service multi-charge lineage remains bounded by the existing source tuple contract; ambiguous or unsupported lineage must remain excluded/warned rather than inferred.
- Full POS payment-mix analytics are not revenue metrics; payment data is intentionally not added to the sales amount calculation in this delivery.
- Development Seed Collections v3 has been rechecked after the final source change; documentation/checksum refresh remains part of the final commit.

## Runtime Sales oracle

The real fixture contains a 1,000 EGP direct invoice, +100 debit correction, -100 credit correction, 800 EGP named POS, 500 EGP anonymous POS, an 800 EGP named POS invoice excluded from Invoicing, a completed -100 EGP POS return, and a failed checkout. The persisted result is **2,200 EGP**. Recommendation evidence uses canonical `sourceType|sourceItemId` identities; the two emitted return-review recommendations both resolve to persisted evidence. The hard evidence bound remains 500 rows; the deterministic unit stress fixture retains the selected lower-value recommendation under that bound.

Technical backend acceptance is **PASS for the executable P5-SALES-03R backend scope**. It is not `MODULE COMPLETE`, does not authorize frontend implementation, and does not start P4. Owner decisions listed above remain open.
