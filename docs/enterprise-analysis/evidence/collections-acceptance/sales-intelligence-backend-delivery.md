# P5-SALES-03 — Backend Delivery Evidence

**Date:** 2026-12-03  
**Scope:** Backend only; no frontend source changed.  
**Baseline:** `552266a1053a03da4eb8bef9b0eaba8c78ab7f0a`

## Delivered

- Added the versioned `sales-intelligence` Analysis definition beside, not instead of, Collections Hygiene v3.
- Added a shared normalized commercial-sales fact contract and owner-controlled source sessions.
- Invoicing reads finalized receivable invoices only, with direct/Sales/Projects/Service classification and POS-source exclusion to prevent named POS invoice duplication.
- POS reads only completed checkout/sale/accounting rows and completed returns; drafts, failed checkouts, recovery states, refunds and credit-note documents are not additional revenue facts.
- Analysis combines source facts with decimal arithmetic, separate currencies, branch narrowing, deterministic canonical evidence identities, mandatory evidence reservation, bounded sampling and a hard 500-row publication fence.
- Recommendations are policy-disabled by default; when explicitly enabled for a test run, every emitted recommendation has an evidence reference that resolves through the persisted evidence identity contract.
- Collections requests without a code remain routed to Collections Hygiene v3 and its existing tests/contracts.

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

- `dotnet test backend/Tests/Modules/Analysis/AnalysisTests.csproj --no-restore --filter 'FullyQualifiedName!~AnalysisPostgresIntegrationTests'` — **9/9 PASS**, including the 2 Sales oracle tests.
- `dotnet test backend/Tests/Modules/Invoicing/InvoicingTests.csproj --no-restore` — **18/18 PASS**.
- `dotnet test backend/Tests/Modules/POS/POSTests.csproj --no-restore` — **32/32 PASS**.
- `dotnet build backend/Backend.sln --configuration Release --no-restore` — **0 warnings, 0 errors**.
- `dotnet test backend/Tests/Architecture/ArchitectureTests.csproj --no-restore` — **23/23 PASS** after the owner-persistence path correction.
- `git diff --check` — **PASS**.
- The PostgreSQL Analysis integration attempt used the local Development connection and failed before test setup because `127.0.0.1:15432` actively refused the connection. No PostgreSQL publication result is claimed here.

## Explicit limitations

- No real PostgreSQL source/publication run has been claimed until a disposable migrated database and admin/runtime connection pair are supplied to the test harness.
- The current implementation does not claim atomic consistency across the independent POS and Invoicing snapshots; source watermarks are retained separately.
- Service multi-charge lineage remains bounded by the existing source tuple contract; ambiguous or unsupported lineage must remain excluded/warned rather than inferred.
- Full POS payment-mix analytics are not revenue metrics; payment data is intentionally not added to the sales amount calculation in this delivery.
- Development Seed Collections v3 oracle remains a regression requirement and must be rechecked after the final code/documentation changes.
