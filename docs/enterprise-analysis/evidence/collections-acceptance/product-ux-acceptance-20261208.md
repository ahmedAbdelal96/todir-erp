# Product/UX acceptance package — 2026-12-08

## Current disposition

**READY_FOR_EXPLICIT_PRODUCT_OWNER_APPROVAL — local non-production evidence only.**

This package is the current Product/UX acceptance boundary for the backend release already accepted by Analysis leadership. It does not declare `MODULE COMPLETE`, production certification, or human approval. The final verification is bound to the local `dev` source at `5fcfb58c2d886a1770f6dd26f2b99e857383ec1d`; the final documentation push SHA is recorded in the manifest and delivery report.

## Real-stack execution

All journeys used local Vite, Release API, Release AnalysisWorker, Docker PostgreSQL and RabbitMQ. No financial or authentication response was mocked.

| Journey | Result | Exact run / database evidence |
|---|---|---|
| Sales populated Arabic/English/mobile/history/review/isolation | PASS | `sales-intelligence-real-stack.spec.ts` **3/3**; populated publication `01a254f4-467c-7b7a-a3d5-f50288c599fb`; `2,200 EGP`, `7` persisted evidence rows, `3` current-policy analyzer recommendations, `0` unresolved evidence references. The companion idempotency publication was `01a254f4-5c96-73e2-b70b-8b3712fcb7e5` (`23` evidence, `3` recommendations); cancellation was `01a254f4-5cfd-7dfc-aaf0-34319925d486`. |
| Sales empty/suppressed and unavailable-history states | PASS | Same real-stack suite; empty publication `01a254f4-6c42-761b-825f-dc8e266f91d0` remained distinct and emitted no recommendations; real cancelled history and a non-financial failed-history state both rendered `عرض الحالة`/`View Status`, never `عرض النتائج`/`Open Result`. |
| Collections populated/review/evidence/history/security/mobile | PASS | `analysis-real-stack.spec.ts` **5/5**; populated publication `01a254cd-7e73-7760-ad06-2cdee0922060`; `622,815 EGP` gross debit, `30,550 EGP` open credit, `592,265 EGP` signed net, `39` evidence, `35` recommendations, `0` unresolved evidence references. |
| Collections empty, forbidden, failed and cancelled states | PASS | Same real-stack suite; actual secondary-entity empty state, restricted-role denial, simulated failed-resource state and cancellation were each asserted separately. |

The matching API and worker logs are stored under `artifacts/analysis-acceptance/product-ux-20261208/logs/`:

- `sales-final-api-20261208.log` / `sales-final-worker-20261208.log` — API and worker publication phases for the Sales runs above.
- `collections-api.log` / `collections-analysis-worker.log` — API and worker publication phases for the Collections run above.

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
- Complete Analysis suite: **46/46 PASS**, including all **16 PostgreSQL integration cases**, using separate `erp_app` runtime and `postgres` admin connections against the local disposable PostgreSQL database. Historical filter snapshots, branch scope, authorization, pagination, RepeatableRead snapshot behavior and legacy Collections compatibility all passed.

## Screenshots

Fresh screenshots were captured after the final relevant frontend source change and visually inspected:

- Sales: `sales-real-summary-ar.png`, `sales-real-channels-ar.png`, `sales-real-dimensions-ar.png`, `sales-real-recommendations-ar.png`, `sales-real-source-details-ar.png`, `sales-real-history-ar.png`, `sales-real-completed-ar.png`, `sales-real-mobile-ar.png`, `sales-real-desktop-en.png`, `sales-real-empty-ar.png`, `sales-real-initial-ar.png`.
- Collections: `02-completed-workspace-ar.png`, `06-compact-history.png`, `10-completed-workspace-en.png`, `11-mobile-ar-390-workspace.png`, `11-mobile-ar-390-workflow.png`, plus evidence/review drawers.

They are under `artifacts/analysis-acceptance/product-ux-20261208/`. The matching final Sales logs are `sales-final-api-20261208.log` and `sales-final-worker-20261208.log`; the worker log contains claim/publication phases for `01a254f4-467c-7b7a-a3d5-f50288c599fb`, `01a254f4-5c96-73e2-b70b-8b3712fcb7e5` and `01a254f4-6c42-761b-825f-dc8e266f91d0`. The package is local evidence and must not be treated as production-capacity certification.

## Current Sales recommendation reconciliation

The current populated run has the same independent financial oracle as the retained historical fixture: `AnonymousPos=500 EGP`, `NamedPos=700 EGP` after the completed `100 EGP` return, and `UnknownLegacyOrigin=1,000 EGP`, totaling `2,200 EGP`. Its persisted source result has `7` evidence rows, `4` source-coverage rows and `7` dimensions. The effective recommendation snapshot is `sales-policy-v1`, fingerprint `d4e62178fcdd580e183ba3183e137cfd6935d16dd090776d96bdb4ee33bb0f17`; it emitted exactly `GROWTH_OPPORTUNITY`, `PRODUCT_GROWTH` and `RETURN_RATE_INCREASE`, each with three persisted evidence links.

The historical `01a2407d-eee3-7b97-bd13-af50045bdfd7` record retained `7` evidence rows and `5` recommendations under its then-current explicit policy configuration. Its retained evidence does not contain a serialized policy fingerprint or rule-level candidate list, so the exact two additional historical candidates cannot be reconstructed honestly. The count difference is therefore a policy/selection-version difference, not a financial reconciliation difference; no recommendation count was forced, and every current recommendation resolves to persisted evidence.

## Supported boundary and remaining approval

Supported: the demonstrated Sales and Collections read-only analysis, persisted result/evidence/recommendation review, history context, Arabic RTL, English LTR, responsive 390px behavior, definition-scoped permissions and fail-closed resource isolation. The clean Subledger regression is resolved at **42/42 PASS** and is not a current defect classification.

Deferred or outside this package: explicit human Product Owner approval, production exposure/capacity certification, historical FX beyond the approved local contract, and durable source-change guarantees where not proven. No new analytical capability was introduced.
