# Product/UX acceptance package — 2026-12-08

## Current disposition

**READY_FOR_EXPLICIT_PRODUCT_OWNER_APPROVAL — local non-production evidence only.**

This package is the current Product/UX acceptance boundary for the backend release already accepted by Analysis leadership. It does not declare `MODULE COMPLETE`, production certification, or human approval. The tested application behavior was exercised from the local `dev` working tree based on `533b83c8792066cd2d62c5fd6666d13503e9abc4`; the final delivery commit contains the verified source and this evidence update.

## Real-stack execution

All journeys used local Vite, Release API, Release AnalysisWorker, Docker PostgreSQL and RabbitMQ. No financial or authentication response was mocked.

| Journey | Result | Exact run / database evidence |
|---|---|---|
| Sales populated Arabic/English/mobile/history/review/isolation | PASS | `sales-intelligence-real-stack.spec.ts` **2/2**; populated publication `01a254cc-761b-7aec-bfea-2d7bdec355d4`; `2,200 EGP`, `7` persisted evidence rows, `3` current-policy analyzer recommendations, `0` unresolved evidence references; Sales sources remained complete for the demonstrated fixture. The previously accepted backend record of 5 recommendations is retained as historical evidence and was not changed or reinterpreted in this Product/UX gate. |
| Sales empty/suppressed state | PASS | Same real-stack suite; the 2035 empty period remained a distinct empty/suppressed state and did not fabricate recommendations. |
| Collections populated/review/evidence/history/security/mobile | PASS | `analysis-real-stack.spec.ts` **5/5**; populated publication `01a254cd-7e73-7760-ad06-2cdee0922060`; `622,815 EGP` gross debit, `30,550 EGP` open credit, `592,265 EGP` signed net, `39` evidence, `35` recommendations, `0` unresolved evidence references. |
| Collections empty, forbidden, failed and cancelled states | PASS | Same real-stack suite; actual secondary-entity empty state, restricted-role denial, simulated failed-resource state and cancellation were each asserted separately. |

The matching API and worker logs are stored under `artifacts/analysis-acceptance/product-ux-20261208/logs/`:

- `sales-api.log` / `sales-analysis-worker.log` — worker publication phases for the Sales run above.
- `collections-api.log` / `collections-analysis-worker.log` — worker publication phases for the Collections run above.

## Confirmed corrections

- Shared navigation now resolves missing English navigation translations to English labels instead of Arabic fallback text, while business data remains untouched.
- History rows expose the analyzed inclusive period, authorized branch scope, request date and completion date without opening a result.
- Date copy is inclusive and business-readable; exclusive end dates remain internal to calculation/API semantics.
- Sales period presets and custom dates update the selection without implicit execution or duplicate context controls.
- Sales and Collections copy removes visible internal definition/version terminology and distinguishes advisory review from financial execution. Sales recommendation amounts are explicitly described as observed amounts, not forecasts or guaranteed savings.
- Mobile shell context is discoverable through the visible entity/branch summary, has accessible names/titles, preserved keyboard focus, and remains free of horizontal document overflow. The active result tab and focus state are asserted.
- Release-gated navigation remains the only discoverability path; no direct route bypass or new permission system was introduced.

## Verification gates

- Frontend unit/slice suite: **321/321 PASS**.
- Frontend architecture and localization: **PASS**; hardcoded-copy guard clean.
- Typecheck: **PASS**.
- API drift: **64 generated API paths PASS**.
- Release controls: **73/73 PASS**.
- Frontend production build: **PASS**; existing large-chunk advisory retained.
- Backend Release solution build: **0 warnings, 0 errors**.
- Backend ArchitectureTests: **23/23 PASS**.

The focused Analysis PostgreSQL test command was also attempted with the local disposable clone. Its 16 integration cases could not authenticate with the current host-admin password, while 30 non-PostgreSQL tests passed; no credential, volume or RLS change was made. This is a backend-environment limitation outside the accepted backend closure and is not counted as a Product/UX pass.

## Screenshots

Fresh screenshots were captured after the final relevant frontend source change and visually inspected:

- Sales: `sales-real-completed-ar.png`, `sales-real-mobile-ar.png`, `sales-real-desktop-en.png`, `sales-real-empty-ar.png`, `sales-real-initial-ar.png`.
- Collections: `02-completed-workspace-ar.png`, `06-compact-history.png`, `10-completed-workspace-en.png`, `11-mobile-ar-390-workspace.png`, `11-mobile-ar-390-workflow.png`, plus evidence/review drawers.

They are under `artifacts/analysis-acceptance/product-ux-20261208/`. The package is local evidence and must not be treated as production-capacity certification.

## Supported boundary and remaining approval

Supported: the demonstrated Sales and Collections read-only analysis, persisted result/evidence/recommendation review, history context, Arabic RTL, English LTR, responsive 390px behavior, definition-scoped permissions and fail-closed resource isolation.

Deferred or outside this package: explicit human Product Owner approval, production exposure/capacity certification, historical FX beyond the approved local contract, durable source-change guarantees where not proven, and the separately governed external Subledger defects. No new analytical capability was introduced.
