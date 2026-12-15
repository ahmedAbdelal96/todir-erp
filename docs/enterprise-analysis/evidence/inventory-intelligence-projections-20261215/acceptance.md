# Inventory Intelligence persisted projections and product acceptance

**Disposition:** Ready for explicit Product Owner visual acceptance for this bounded correction. This is local, non-production evidence. It does not declare Inventory module completion or production certification.

**Baseline:** `42aea7d16426977024b0c3759d900290182a3c28`  
**Tested implementation source:** `c35dff6e8731240cd8c16dff52f4e9dcf9412283`.  
**Scope:** typed, persisted Inventory Intelligence projections and populated Arabic/English analytical presentation. Previously accepted owner-source, authorization and saved-result behavior was reused; the suspended Inventory Operational Excellence mission was not resumed.

## Delivered behavior

- The analyzer persists typed summary, product/scope availability, demand coverage, movement, product/category value, lot risk, operational risk, and recommendation identity projections alongside the existing saved result.
- Stable product, warehouse/scope, category and lot identities drive grouping. Display names are presentation only.
- Availability separates physical, reserved, free, confirmed demand, covered demand, uncovered demand and supported open supply by compatible product/UOM scope. The saved projection in the fixture records demand `10`, covered `6`, uncovered `4` (60%/40%). Old saved snapshots that omit the optional coverage fields deserialize with null values; absent demand remains unknown rather than zero.
- Movement distinguishes observed gross issues from eligible net consumption and does not label zero observed consumption as obsolete stock.
- Value concentration is grouped by product/category and currency, gated by value permission, and is not inferred from sampled evidence or recommendation limits.
- Expired and near-expiry lots are separate, identified risk rows. Unsupported valuation, historical FX, turnover, replenishment, and unapproved materiality claims remain suppressed.
- The overview presents decision indicators, prioritized business recommendations and a persisted covered/uncovered demand comparison. Navigation, view changes and filters use the saved result and do not start new analysis jobs.
- The existing result lifecycle, evidence details, recommendation review, permission revocation, scope handling, RTL/LTR and mobile layout remain in place.

## Independent numerical and persistence checks

- Focused PostgreSQL-backed analyzer tests: `28/28 PASS`, including saved-projection serialization/backward compatibility and independently stated demand coverage expectations.
- The live owner-source comparison captured physical/reserved totals by UOM: `EA 5/0`, `KG 13/2`, `PACK 9/2`. This deliberately preserves the observed distinction between physical and reserved amounts; it does not rewrite source quantities to make a row appear intuitive.
- Persisted carrying-value oracle: **21.25 EGP**, independently reconciled to owner-source values. Permission-restricted result omits protected financial details.
- The real saved run and recommendation review persisted under run `01a27a51-eef1-7e07-a1fd-775f7d828b32`; concurrent idempotency intent `01a27a51-c094-7286-971d-2b263b766314`.
- Warehouse-scoped saved run: `01a27a52-5607-712d-8788-2a89de9a463c`.
- Issue and reversal analysis runs: `01a27a52-6292-7024-abc0-75038def020b` and `01a27a52-89f9-70e0-a14d-084311cd0fc7`.
- Permission-revocation run: `01a27a52-a151-740c-b4ca-02836592e019`; the revoked source was denied and the unauthorized cached result removed.
- Failed source-lifecycle run `01a27a52-be74-7212-97fc-edf069285ae9` preserved the previously published result. Cancelled refresh `01a27a52-2c04-7993-ad0e-31bdb642e7c6` likewise left the prior result available.
- Result/evidence/recommendation access after revocation and cross-entity denial were exercised against run `01a27a51-eef1-7e07-a1fd-775f7d828b32`.

## Verification

One local disposable PostgreSQL acceptance runtime (`TestId=invintel-projections-20261215`) applied 346 ordered migration scripts across 31 module manifests, then canonical Development Seed `2026-10-10`. The real API, AnalysisWorker, PostgreSQL and browser were used. The runner and its owned API/Worker/Vite processes completed cleanup; no shared development database or volume was reset.

- `dotnet test backend/Tests/Todir.Tests.csproj -c Release --no-restore --filter FullyQualifiedName~InventoryIntelligenceAnalyzerTests`: **28/28 passed**.
- `node --test frontend/modules/inventory/tests/inventory-intelligence.test.ts`: **5/5 passed**.
- `pnpm typecheck`: passed.
- `pnpm run architecture:frontend`: passed, including frontend localization verification.
- `pnpm --dir frontend build`: passed; existing large-chunk advisory remains.
- API Release build: passed, 0 warnings / 0 errors.
- AnalysisWorker Release build: passed, 0 warnings / 0 errors.
- Real-stack Playwright `frontend/tests/e2e/inventory-intelligence-real-stack.spec.ts`: **2/2 passed**, one Chromium worker. The journey verified saved-result-first behavior (route/filter/reload without implicit run), persisted result and recommendation review, cancellation/failure retention, scoped execution, permission revocation and cross-entity denial.

Matching process output is in `logs/api.stdout.log`, `logs/analysis-worker.stdout.log`, and `logs/vite.stdout.log`; error streams are also retained. The exact Playwright run and service exit/readiness records are in `logs/playwright.log` and `logs/runtime-status.txt`.

## Inspected screenshots

All screenshots below were captured from the final passing real-stack run and opened for visual inspection.

| View | Evidence |
|---|---|
| Arabic populated overview and demand coverage | [ar-inventory-overview-1440.png](screenshots/ar-inventory-overview-1440.png) |
| Availability | [ar-availability-1440.png](screenshots/ar-availability-1440.png) |
| Product movement and nonmoving stock | [ar-movement-1440.png](screenshots/ar-movement-1440.png) |
| Authorized financial values | [ar-financial-values.png](screenshots/ar-financial-values.png) |
| Restricted financial values | [ar-financial-restricted.png](screenshots/ar-financial-restricted.png) |
| Expired/near-expiry and operational risks | [ar-risks-1440.png](screenshots/ar-risks-1440.png) |
| Recommendation evidence and source | [ar-recommendation-evidence-1440.png](screenshots/ar-recommendation-evidence-1440.png) |
| Recommendation list | [ar-recommendations-1440.png](screenshots/ar-recommendations-1440.png) |
| Saved history | [ar-history-1440.png](screenshots/ar-history-1440.png) |
| English overview | [en-inventory-overview-1440.png](screenshots/en-inventory-overview-1440.png) |
| Arabic mobile overview | [ar-mobile-390.png](screenshots/ar-mobile-390.png) |
| Cancelled refresh retains prior result | [ar-refresh-cancelled-preserved.png](screenshots/ar-refresh-cancelled-preserved.png) |
| Failed refresh retains prior result | [ar-refresh-failed-preserved.png](screenshots/ar-refresh-failed-preserved.png) |

## Boundaries

This evidence supports the bounded analytical projections and presentation correction only. It does not claim live optional-source outage certification, historical valuation/FX, production capacity, Inventory Operational Excellence completion, production exposure, or `MODULE COMPLETE`. Explicit Product Owner visual acceptance remains outstanding.
