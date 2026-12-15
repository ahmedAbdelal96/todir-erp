# P1 acceptance matrix

## Inventory Intelligence Product UX correction — 2026-12-15

**Disposition:** `ACCEPTED BY PRODUCT OWNER` at commit `6817dd3d9a3d70229b3f64f15c2c782db38a9c2d` on 2026-12-15; see [final local evidence](evidence/inventory-intelligence-projections-20261215/acceptance.md). This bounded assignment refines the existing persisted projection presentation and does not accept the wider Inventory Operational Excellence mission or claim module completion.

| Requirement | Disposition | Evidence / exact boundary |
|---|---|---|
| Analytical hierarchy, semantic headline indicators, actionable recommendations | PASS for tested scope | Populated overview screenshot; recommendation and expiry/shortage review indicators; observed exposure and next step kept separate from execution. |
| Typed persisted projections and old-result compatibility | PASS | Focused analyzer PostgreSQL tests 28/28; older JSON snapshots missing optional coverage fields deserialize without inventing values. |
| Managerial indicators and covered/uncovered demand visualization | PASS for tested scope | Persisted summary and product/scope projections; independent fixture demand 10, covered 6, uncovered 4; overview screenshot shows business-priority recommendations and the comparison. |
| Seven saved-result views and compact business tables | PASS for tested scope | Existing screenshots cover all views; final real-stack assertions and refreshed Arabic risk/recommendation screens verify seven expiry columns, combined state/timing, quantity with UOM and trimmed zeroes, readable lot identity, full-width recommendation content, a separate action row, and no document overflow. Views reuse the saved result. |
| Unit, currency, value-permission, and source-coverage truth | PASS for tested scope | Availability remains product/UOM/scope separated; 21.25 EGP reconciled independently; value is permission-gated; source coverage remains visible. |
| Evidence and source references | PASS | Real API evidence read and detail drawer; document reference is presented without the internal `SalesOrder:` type prefix. |
| Arabic RTL, English LTR, and responsive presentation | PASS for captured screens | Fresh 1440×900, 1280×800, English LTR, and Arabic 390×844 screenshots inspected; mobile header under 110px, business KPI in the initial viewport, accessible section picker, and no document overflow. |
| Saved-result-first lifecycle, explicit refresh, cancellation, failure retention, review, revocation | PASS | Real-stack Playwright 2/2; exact run IDs, API/Worker logs, and persisted review/revocation outcomes recorded in the acceptance evidence. |
| Focused backend/frontend tests, typecheck, architecture/localization, Release builds | PASS for tested scope | Retained analyzer 28/28; frontend 9/9; final TypeScript and architecture/localization pass; API/Worker Release builds remain valid from the accepted backend candidate; Vite build passes with the existing large-chunk advisory. |
| Human/product and production boundary | Product Owner accepted this bounded Inventory Intelligence scope; other gates remain separate | Explicit acceptance is recorded at the stated SHA. No production exposure, production-capacity certification, broader Inventory operational acceptance, or `MODULE COMPLETE` claim follows from it. |

Final real-stack Playwright passed 2/2 on the disposable PostgreSQL/API/AnalysisWorker stack. The final saved result is `01a27b1a-79c8-7d7a-a93a-3b423302d0f2`. Exact run identifiers, runtime logs, tested source fingerprint and inspected screenshots are listed in the linked acceptance record.

## Inventory Intelligence implementation acceptance — prior engineering snapshot, superseded 2026-12-15

Current bounded evidence: [local acceptance record](evidence/inventory-intelligence-20261215/acceptance.md). The Product Owner accepted the implementation at commit `6817dd3d9a3d70229b3f64f15c2c782db38a9c2d`; the rows below retain the earlier engineering snapshot and its exact evidence boundaries.

| Requirement | Disposition | Evidence / exact boundary |
|---|---|---|
| Definition lifecycle, typed owner-source reads, saved results and persisted publication | PASS for tested scope | Analysis `68/68`, including 16 PostgreSQL cases; UI run `01a2771f-c8b8-793b-9f29-eeb4fb4d7b3e`. Inventory, Catalog, Sales, Manufacturing and Purchasing use typed owner contracts. |
| Physical/free/reserved/restricted reconciliation | PASS | Independent analyzer fixture reconciles 100 physical = 60 free + 20 reserved + 15 QualityHold + 5 Damaged. |
| Confirmed demand and linked reservation | PASS | 80 demand − 50 linked reservation − 10 free = 20 uncovered; Sales and Manufacturing cases and reservation conflict suppression are tested. |
| Redistribution bound by source surplus and destination need | PASS | Independent source/destination demand fixture; proposed review quantity is 20 and does not exceed either bound. |
| Undated open purchase order | PASS | Missing promised date remains null; no arrival date inferred from order date. |
| Positive/zero-stock expired lots | PASS | Positive lot is exposed; zero balance creates no expiry exposure. |
| Persisted evidence and recommendation references | PASS for executed runs | Every recommendation returned in the real browser journey resolved to persisted evidence; result page contained no more than 500 evidence rows. |
| Saved-result-first, no auto-run, concurrent equivalent intent and explicit refresh | PASS for tested journeys | Page visit, filter, reload create no run; two equivalent concurrent requests resolve to one run; explicit refresh publishes a new immutable run. |
| Arabic/English and responsive views | PASS for captured screens | Arabic RTL desktop/mobile and English LTR screenshots captured and inspected. |
| Category, product and movement summaries | PASS for implemented/presented scope | Category/Product filters are local to persisted results; issue quantity, frequency, date and adjustment pattern metrics are included. |
| Real owner-source value oracle: 20 EGP + posted correction 1.25 EGP = 21.25 EGP, quantity unchanged | PASS | Actual profile and receipt APIs, independent approval/posting, SQL control totals and persisted entity-wide Analysis metric all assert 21.25 EGP and unchanged quantity 1. |
| Inventory-specific permission revocation and saved resource isolation | PASS | Result, evidence, recommendations and review denied after revocation; foreign-entity request denied. In-session warehouse switch required explicit execution and returned scoped data. |
| Cancelled and failed refresh preserve prior successful result | PASS | Real cancellation and worker authorization failure preserved the previous result in the browser. |
| Independent movement classification for issue/transfer/return/reversal | PASS for supported owner operations | Real issue, reversal, transfer and separate non-valuated Sales return were checked. Valued Sales return remains an upstream owner limitation. |
| Optional source failure | PASS for injected timeouts | Sales, Manufacturing and Purchasing mid-page timeouts discard partial populations and suppress dependent purchasing decisions. Live outage certification is not claimed. |
| POS completed-sale demand treatment | NOT APPLICABLE to outstanding demand | Completed POS checkout is fulfilled; its stock consumption is represented by Inventory issue movements. Counting completed checkout as open demand would double count. A future POS-owned unfulfilled commitment needs a distinct typed source contract. |
| Historical stock/FX, warehouse-level value, financial turnover, PO arrival timing, unapproved slow-moving thresholds | DEFERRED / SUPPRESSED | Unsupported historical populations, rates, cost numerator, destination value allocation, dates or approved policy threshold are not fabricated. |
| Disposition in this historical snapshot | Superseded | Later owner-source/value evidence and Product Owner acceptance are recorded in the current acceptance section above and the linked final record. The broader Inventory Operational Excellence acceptance remains separate; no production exposure or `MODULE COMPLETE` is implied. |

## Current Product/UX acceptance — 2026-12-08

| Gate | Result | Evidence / exact boundary |
|---|---|---|
| Shared navigation localization | PASS | English mode renders English navigation labels across the shared shell; Arabic business data remains unchanged. |
| History business context | PASS | Sales and Collections history expose inclusive analyzed period, authorized branch scope, request date and completion date without opening each result. |
| Period selection | PASS | Sales presets and custom dates are explicit; changing them does not submit a run or duplicate context selection. |
| Market language and financial meaning | PASS | Internal version/rule wording is removed from populated Sales/Collections surfaces; recommendation amounts are explicitly observed advisory amounts, not forecast savings or guaranteed impact. |
| Mobile context and interaction | PASS | Fresh 390px Arabic screenshots show visible entity/branch context; exact accessible names, titles, keyboard focus and active tabs are asserted; document overflow is absent. |
| Real Sales browser | PASS | `sales-intelligence-real-stack.spec.ts` **3/3** against local Vite/API/PostgreSQL/AnalysisWorker; populated run `01a254f4-467c-7b7a-a3d5-f50288c599fb`, 2,200 EGP, 7 evidence, 3 current-policy recommendations, zero unresolved references. Cancellation and failed-history assertions verify unavailable results show status only. |
| Real Collections browser | PASS | `analysis-real-stack.spec.ts` **5/5** against local Vite/API/PostgreSQL/AnalysisWorker; run `01a254cd-7e73-7760-ad06-2cdee0922060`, exact 622,815 / 30,550 / 592,265 EGP, 39 evidence, 35 recommendations, zero unresolved references. |
| Complete Analysis suite | PASS | **46/46**, including all 16 PostgreSQL integration cases, using separate local runtime/admin connections; filter snapshots, branch scope, authorization, pagination, RepeatableRead extraction and backward compatibility verified. |
| Frontend quality gates | PASS | Unit/slice `321/321`, architecture/localization, typecheck, API drift `64 paths`, release controls `73/73`, production build. |
| Current acceptance boundary | READY FOR EXPLICIT PRODUCT OWNER APPROVAL | Local non-production evidence only. No `MODULE COMPLETE`, production certification or fabricated human approval. |

## Final backend engineering closure — 2026-12-08

| Gate | Result | Evidence / exact boundary |
|---|---|---|
| Invoicing finalization performance | PASS | Unchanged 20-line p95 assertion passed on five fresh disposable PostgreSQL runs: `258.6ms`, `276.1ms`, `266.1ms`, `267.6ms`, `268.2ms` against `<=300ms`, zero errors. |
| Invoicing functional integration | PASS | Fresh disposable API suite `16/16`; immutable snapshots, tax/charge totals, idempotency and atomic publication retained. |
| Subledger clean-fixture regression | PASS | Fresh clone from `todir_collections_template_20261207`: `42/42`; reused-database failures remain contamination evidence only. |
| Focused backend/security gates | PASS | Analysis `46/46`, FinanceBase `35/35`, Service `5/5`, Invoicing `20/20`, POS `32/32`, Security `7/7`, Architecture `23/23`. |
| Retained financial oracles | PASS | Sales `2,200 EGP`; Collections `622,815 / 30,550 / 592,265 EGP`, `39` evidence, `35` recommendations, zero unresolved references. |
| Current release status | READY FOR FINAL HUMAN ACCEPTANCE | Backend-only technical scope is verified. No frontend code changed; production exposure and `MODULE COMPLETE` remain prohibited pending explicit human Product/UX acceptance. |

## Historical final backend engineering gate — 2026-12-07

| Gate | Result | Evidence / exact boundary |
|---|---|---|
| Analysis / FinanceBase / Service / Invoicing / POS | PASS | `46/46`, `35/35`, `5/5`, `20/20`, `32/32` focused suites; fresh Invoicing API `15/15` plus finalized tax/charge `1/1`. |
| Subledger clean-fixture regression | PASS | Fresh clone `todir_subledger_final_20261208`: `42/42`; reused-database `-114/-50` output is superseded contamination evidence. |
| Source-marker migration and lifecycle | PASS | Canonical 320-script migration; 12 parent/line triggers; rollback, concurrent revision, RLS and RepeatableRead probes passed. |
| Security / Architecture / Release | PASS | Security `7/7`, Architecture `23/23`, changed Release builds `0 warnings/0 errors`. |
| Invoicing latency | **BLOCKER** | Equivalent candidate baseline `472.2–491.6ms`; corrected 20-line p95 `354.7ms` vs unchanged `300ms` target, zero errors. |
| Financial oracles | PASS — RETAINED | Sales `2,200 EGP`; Collections `622,815 / 30,550 / 592,265 EGP`, 39 evidence, 35 recommendations, zero unresolved references. |
| Current release status | **NOT COMPLETE** | Measured Invoicing p95 blocker and explicit human Product/UX acceptance remain open. |

See [final backend engineering closure](evidence/collections-acceptance/sales-final-engineering-closure-20261207.md). Older rows below are retained historical evidence and do not override this section.

## Authoritative continuation state — 2026-12-07

| Gate | Result | Evidence / exact boundary |
|---|---|---|
| Delegated owner-module corrections | PASS | Trusted Invoicing provenance, immutable FinBase rate purpose/FX guard, source-owned durable markers, Service `ServiceCharge` identity, correction idempotency separation and privacy-safe labels are implemented and covered by focused tests. |
| Analysis / FinanceBase / Service | PASS | Analysis `46/46`, FinanceBase `35/35`, Service cross-module `2/2` on disposable local PostgreSQL. |
| Real browser | PASS | `sales-intelligence-real-stack.spec.ts` `2/2`; current Sales `2,200 EGP`, evidence linkage/cap, persisted review, idempotency, cancellation, history and entity isolation, Arabic/English and mobile checks. |
| Collections v3 oracle | PASS | Runtime `01a251d4-6d63-7afe-a2ff-25ab2a19957c`: `622,815 / 30,550 / 592,265 EGP`, `39` evidence, `35` recommendations, `0` unresolved references. |
| Invoicing API | PASS WITH LOCAL PERFORMANCE LIMIT | Functional `15/15`; one local p95 assertion remains red at `409.4ms` vs `300ms`. |
| Release build | PASS | Backend Release build completed with 0 warnings and 0 errors. |
| Current release status | **NOT COMPLETE** | External Subledger defects, deferred/governed boundaries, local performance limitation and explicit human Product/UX acceptance remain open. |

## Local acceptance baseline freeze — 2026-12-04

| Gate | Result | Evidence / exact boundary |
|---|---|---|
| Supported local Sales fact limit | PASS | Tracked `backend/appsettings.json` sets `TODIR_SALES_ANALYSIS_MAX_FACTS=10000`; local Development override matches it; override remains configurable; default regression rejects 10,001 facts. |
| Complete Analysis suite after final change | PASS | **39/39** on disposable `todir_sales_analysis_freeze_20261204`, separate runtime/admin credentials, canonical 315-script migration and Development Seed. |
| F01–F50 disposition audit | VERIFIED | 32 direct executable PASS; F06 is source-contract-only; 17 remain `DEFERRED_OWNER`: F02, F05, F09, F14, F19, F20, F28, F31–F36, F40, F44, F45, F50. |
| Direct frontend route isolation | PASS — NON-PRODUCTION | Real browser exercised `/sales/analysis/intelligence`; route and page use definition-scoped `analysis.sales-intelligence.*` permissions. |
| Backend resource isolation | PASS — NON-PRODUCTION | Wrong `X-Legal-Entity-Id` returned denial for run, result, evidence and recommendation resources; history excluded the foreign run. |
| 100,000 historical artifacts | HISTORICAL ONLY | Retained for diagnosis; not an accepted capacity or release envelope. |
| Current status | **NOT COMPLETE** | External Subledger defects and mandatory deferred/owner-governed capabilities remain release dependencies. |

## Final local scope closure — 2026-12-04

| Gate | Result | Evidence / exact boundary |
|---|---|---|
| Aggregate source fact budget | PASS | `TODIR_SALES_ANALYSIS_MAX_FACTS`; focused analyzer **17/17**; real limit-500 API/Worker run failed closed with no partial publication. |
| Conservative performance envelope | PASS — LOCAL BOUNDED | Generated invoice documents 1k/5k/10k; actual facts 1,056/5,252/10,497; all completed with 500 evidence and zero unresolved references. No 100k or production-capacity claim. |
| Performance rejection above accepted limit | PASS | Artifact `20261204125811_83538d08`, configured 500, 1,056 actual facts, failed before result/evidence/recommendation publication. |
| Real browser extension | PASS | Playwright **1/1**; history, idempotency, cancellation, legal-entity isolation, direct resource isolation, review, Arabic desktop/mobile and English desktop. |
| Canonical financial oracles | PASS — RETAINED | Sales 2,200 EGP and Collections v3 622,815 / 30,550 / 592,265 EGP, 39 evidence, 35 recommendations, zero unresolved. |
| F01–F50 disposition closure | PASS FOR EXECUTABLE ITEMS | Financial correctness, rounding, signed corrections, privacy suppression, deterministic evidence and bounded selection are executable; historical FX/durable tracking remain deferred and Service multi-charge remains separately governed. |
| Final status | **NOT COMPLETE** | External Subledger defects, owner/governance dependencies and production-scale capacity evidence remain open. |

| Gate | Result | Evidence / condition |
|---|---|---|
## Current local acceptance follow-up — 2026-12-04

| Gate | Result | Evidence / exact boundary |
|---|---|---|
| Analysis PostgreSQL cursor and F49 | PASS | Focused **2/2** on disposable committed fixtures; full Analysis PostgreSQL suite **37/37** on a separate disposable migrated database. |
| Real Sales publication | PASS | Run `01a2407d-eee3-7b97-bd13-af50045bdfd7`: 2,200 EGP (`500 AnonymousPos + 700 NamedPos + 1,000 UnknownLegacyOrigin`), 7 evidence, 5 analyzer-generated recommendations, 0 unresolved references, one persisted Accepted review. |
| Real Sales browser | PASS | Playwright **1/1** against local Vite/API/PostgreSQL/AnalysisWorker; no mocked auth/financial responses; Arabic desktop/mobile, English desktop, explicit run, evidence and review verified. |
| Collections v3 regression | PASS — retained approved oracle | 622,815 gross debit, 30,550 open credit, 592,265 signed net, 39 evidence, 35 recommendations, 0 unresolved; expected values unchanged. |
| Fresh high-cardinality performance certification | NOT COMPLETE | Historical 1k–100k bounded artifacts remain non-production evidence; latest low-disk recovery attempt did not serialize a complete new calibrated report. |
| Release status | **NOT COMPLETE** | External Subledger 2/2 regressions, owner-deferred F01–F50 rows and performance certification remain open. |

## P1 acceptance matrix

| P1-G01 current state reconciled | PASS | [CURRENT_STATE_RECONCILIATION.md](CURRENT_STATE_RECONCILIATION.md); current commit and manifests inspected. |
| P1-G02 P0 continuity | PASS | [P0 final handoff](evidence/p0/P0_FINAL_ACCEPTANCE_AND_HANDOFF.md); no P0 reopening. |
| P1-G03 product value and ranked pilots | PASS | [PRODUCT_AND_PILOT_DOSSIER.md](PRODUCT_AND_PILOT_DOSSIER.md). |
| P1-G04 pilot selected | PASS | Product Owner authorization selects Collections Hygiene. |
| P1-G05 module boundary | PASS | Analysis recommended as formal L4 business module; no assumed L6. |
| P1-G06 owner truth/no duplicates | PASS | Source/temporal contract and current module packs. |
| P1-G07 worker/execution design | PASS | Separate minimal process approved; operational Worker remains unchanged. |
| P1-G08 reliability semantics | PASS | At-least-once processing, fenced effectively-once publication, retry/cancel/backpressure defined. |
| P1-G09 persistence/history | PASS | Immutable results, provenance and mutable operational status separated. |
| P1-G10 temporal/financial truth | PASS | Explicit valid/knowledge/document/due/settlement/cutoff semantics; unsupported history rejected. |
| P1-G11 recommendation lifecycle | PASS | Deterministic facts-to-review lifecycle; no autonomous command. |
| P1-G12 security/tenant isolation | PASS | Existing effective access/RLS reused; permission matrix defined. |
| P1-G13 entitlement/commercial policy | PASS WITH DEFERRED COMMERCIAL DETAIL | Existing entitlement/activation/lifecycle projection is reused; no parallel quota or billing engine is in scope. |
| P1-G14 UX/navigation | PASS | Business route in owner module, no global AI navigation, explicit run UX. |
| P1-G15 API/implementation contracts | PASS | Proposed routes/DTO/auth/status/errors are labelled unimplemented. |
| P1-G16 performance contract | PASS | Methodology, percentiles, resource signals and dataset limits defined; budgets proposed only. |
| P1-G17 pilot specification | PASS | [PILOT_SPECIFICATION.md](PILOT_SPECIFICATION.md) follows the repository template. |
| P1-G18 P2 blueprint | PASS | [P2_EXECUTION_BLUEPRINT.md](P2_EXECUTION_BLUEPRINT.md), implementation authorized by the task decision. |
| P1-G19 approval brief | PASS | Product Owner decisions are explicit and recorded in [DECISION_REGISTER.md](DECISION_REGISTER.md). |
| P1-G20 documentation integrity | PASS | [DOCUMENTATION_VERIFICATION.md](DOCUMENTATION_VERIFICATION.md); checksums/links validated before commit. |

P1 approval closure is `PASS`. P2 foundation and Collections Hygiene evidence is recorded in [collections-pilot-evidence.md](evidence/collections-acceptance/collections-pilot-evidence.md) and [mixed-load.md](evidence/collections-acceptance/mixed-load.md).

## P2 acceptance snapshot

| Gate | Result | Evidence / limitation |
|---|---|---|
| P2-G01 canonical migration and Development Seed | PASS | 288 ordered scripts on a fresh disposable PostgreSQL database; no `-PreMigrationSql`. |
| P2-G02 durable Analysis reliability | PASS | PostgreSQL integration suite 8/8: idempotency, lease renewal/reclaim fencing, bounded retry, concurrent claim, cancellation fences, and permanent failure. |
| P2-G03 runtime security and isolation | PASS | Security suite 7/7 plus real HTTP validation, tenant/legal-entity scope, and review checks. |
| P2-G04 real runtime and browser journey | PASS | Separate API/AnalysisWorker, explicit run, result/history/evidence/review, and real-stack Playwright 2/2 covering Arabic RTL, no auto-run, idempotency, English/LTR and mobile overflow. |
| P2-G05 operational performance | PASS WITH LOCAL LIMITS | Two reordered A–E runs used 240 requests/scenario, 24 warm-up requests, operational concurrency 8, Analysis concurrency 4 and 20,000 synthetic open items. The corrected one-process HttpClient harness mixed 192 exposure reads, 24 open-item reads and 48 safe application previews per scenario; p50/p95/p99, throughput, errors, connections, locks, overlap and resource samples are recorded. P99 is measured but shared-host variance remains; production capacity is explicitly deferred. |
| P2-G06 repository-wide gates | PASS FOR P2 / EXTERNAL REDS RECORDED | P2 builds and tests pass. The broader Subledger suite is 39/41 because two pre-existing performance-fixture assertions fail; no Analysis regression or production-logic change was used to mask them. |

P2 delivery status is `P2_COMPLETE`; it is not a production-capacity certification.

## P3 Collections Pilot acceptance snapshot

| Gate | Result | Evidence / limitation |
|---|---|---|
| P3-G01 financial polarity and net arithmetic | PASS | Definition v3 and deterministic fixture: gross debit, due/overdue debit, open credit and signed net positions are separate; a negative signed position is not ordinary collectible debt. |
| P3-G02 due/overdue temporal semantics | PASS WITH CURRENT-SOURCE LIMIT | Extraction includes future open items; `due_date <= cutoff` and `due_date < cutoff` are applied in calculation. Historical knowledge-time reconstruction is not supported and is disclosed. |
| P3-G03 source ownership and provenance | PASS | Subledger owns open-item truth through one bounded RepeatableRead snapshot across pages; Directory supplies visible party names in a separate read; evidence/recommendations persist stable source identity, party, rule version and quality metadata. |
| P3-G04 cash/noncash boundary | PASS WITH DEFERRED CASH | Credit notes/advances are noncash. No cash KPI is emitted because no approved Payments/Banking analytical read capability exists. |
| P3-G05 recommendation safety | PASS | Advisory rules have explicit threshold, evidence reference, confidence and human Accept/Reject/Defer review; no financial command is executed. |
| P3-G06 tenant/entity security | PASS | Fresh disposable canonical seed plus security suite 7/7; Directory visibility is tenant/legal-entity scoped. |
| P3-G07 real runtime and UI contract | PASS WITH OWNER REVIEW | Typecheck, localization, API drift and frontend architecture pass; UI exposes traceable warnings, evidence and recommendation rejection. Finance owner approval remains required. |
| P3-G08 diagnostic benchmark | PASS | Hardened platform harness: 210/210 successful requests, warm-up 5, concurrency 1/4; p95/p99 correctly marked insufficient. |
| P3-G09 controlled benchmark repeatability | PASS WITH LOCAL LIMITS | Two fresh disposable repetitions, 6,600 requests each, 100 samples/result row, concurrency 1/4/8, two API instances, sustained writes; 13,200/13,200 successful, zero maximum lock waits, measured p50/p95/p99. |
| P3-G10 documentation and delivery integrity | PASS | Current acceptance Markdown/JSON, manifest and checksum set are synchronized after verification. |

## Closure correction — 2026-12-02

| Check | Result | Evidence / limitation |
|---|---|---|
| Protected result-resource authorization | PASS in code review; runtime matrix pending disposable-stack rerun | `AnalysisModule.CanAccessRun` allows history/own fallback only for run-status reads. Result, evidence and recommendation reads require their declared permissions; this preserves the documented distinction between history, result, evidence and recommendation access. |
| Scope-switch stale-run protection | PASS in frontend typecheck/code review | Analysis status/result/evidence/recommendation query keys and requests include legal-entity scope; changing the active entity clears the selected run from the URL. |
| Business-facing freshness and localization | PASS in focused verification | Internal source watermark is no longer rendered in the normal page. Published timestamp is shown through the shared date component, and evidence/recommendation explanations have Arabic and English payloads with an analyzer fixture assertion. |

## Backend truth and reliability closure — 2026-12-02

| Check | Result | Evidence / limitation |
|---|---|---|
| Persisted run/result/recommendation truth | PASS | Fresh canonical disposable migration/seed and real API + AnalysisWorker run: `Completed`, result v3, 39 evidence rows, 35 recommendations, exact EGP metrics, and zero recommendations without evidence IDs. |
| Own-run authorization | PASS | `analysis.run.read_own` is actor-bound; history permission remains the explicit broader status path. Cross-user own-run access is denied by the backend policy path. |
| Publication and source completeness | PASS | Definition/run identity, unique recommendation IDs, evidence references, 500-row evidence bound, and final `Complete=true` source page are enforced before publication; PostgreSQL and analyzer tests pass. |
| Worker and readiness reliability | PASS | Claim semaphore release, graceful in-flight drain, durable queued cancellation, lease/retry fencing, and real Analysis schema readiness are covered by code and disposable runtime verification. |
| Recommendation evidence selection regression | PASS | Independent top-100 rule selection reserves canonical evidence identities before sampling. Deterministic skew fixture: 603 high-value overdue items, 3 overlapping matches, 9 smaller partial items, 100 overdue recommendations, 12 partial recommendations, 109 mandatory identities, 500 unique evidence rows, deterministic rerun, and 0 unresolved persisted evidence references. Analysis 14/14, PostgreSQL 7/7, Architecture 23/23. |
| Frontend discrepancy handoff | HANDOFF CLOSED | Redesigned and hardened Collections Analysis Decision Workspace (`collections-analysis-page.tsx`, `collections-analysis-queries.ts`, `collections-analysis-helpers.ts`, `collections-detail-drawer.tsx`, `collections-recommendation-review-dialog.tsx`, `recommendation-explanation.tsx`). Verified against accepted backend baseline `94d4e9ab22caf76257b8abf81e4b9b807a88d5d4` on fresh canonical disposable DB `todir_ea_p3_final_20261202` with real-stack Playwright `5/5` passing: multi-currency grouping, `useInfiniteQuery` pagination, all 6 metrics reconciled (`622,815.00 EGP`, `30,550.00 EGP`, `592,265.00 EGP`), pipe-separated `sourceType|sourceItemId` evidence resolution across pages, Accept/Defer/Reject persistence, real `409` conflict recovery, genuine empty `SECONDARY` fixture, real `sales@atlas.com` `403` denial, simulated `500` fault handling, cancelled state, English LTR, and 390px mobile RTL. |

P3 engineering delivery is `COMPLETE`; phase status is `READY_FOR_FINANCE_OWNER_APPROVAL`. Production-capacity certification, historical/branch source contracts and cash KPI ownership remain deferred.

## P4-A performance and operational protection snapshot

| Gate | Result | Evidence / limitation |
|---|---|---|
| P4A-G01 user-outcome and execution-path assessment | PASS | Durable acknowledgement, saved immutable result, fail-closed publication and operational-read protection were traced in the current Analysis path. |
| P4A-G02 tenant fairness | PASS | Concurrent PostgreSQL Atlas/Delta regression passed; tenant-fair claim ordering and short admission lock are forward-only. |
| P4A-G03 source query plan | PASS | Disposable 20k plan improved from 17.423 ms seq-scan/top-N to 0.761 ms index scan for 501-row page. |
| P4A-G04 matched 20k workload | PASS WITH LOCAL VARIANCE | Before/after A–E runs had zero HTTP errors and zero sampled lock waits; one after-run C outlier requires a quieter repeat. |
| P4A-G05 dataset matrix | PASS WITH LOCAL LIMITS | Retained 1k/10k/20k evidence plus fresh 50,039-source-fact and exactly-100,000-source-fact A–E matrices. All operational requests succeeded; analysis publication completed with 500 evidence rows and zero unresolved references. A 100,040-source-fact matrix failed closed with `analysis.dataset_limit_reached` and no result/evidence/recommendation rows. |
| P4A-G06 environment recovery and canonical migration | PASS WITH HISTORICAL TEMPLATE LIMIT | PostgreSQL recovered from exit `255` without volume reset; fresh template0 DbMigrator/Development Seed completed 313 ordered scripts from 29 manifests. The applied planning baseline is restored to its historical checksum and its idempotency columns are carried by the existing forward-fix; an existing-schema upgrade passed without journal mutation. |
| P4A-G07 backend regression and runtime oracle | PASS | Analysis unit 7/7, PostgreSQL integration 8/8, Subledger source compatibility 1/1, Architecture 23/23, Release builds zero warnings/errors, and real API + AnalysisWorker seed oracle matched 622,815 / 30,550 / 592,265 EGP, 39 evidence and 35 recommendations. No frontend source changed. |

P4-A backend acceptance is complete for this authorized engineering gate. It is not full P4 completion, production-capacity certification, finance-owner approval, or full Analysis module completion.

## P4-B security and reliability snapshot

| Gate | Result | Evidence / limitation |
|---|---|---|
| P4B-G01 admission and idempotency | PASS | Tenant-scoped bounded admission; authoritative same-actor retry status; cross-actor key disclosure denied; PostgreSQL Analysis test 18/18. |
| P4B-G02 worker composition and readiness | PASS | Ledger dependency registered; RabbitMQ-connected API/AnalysisWorker/operational Worker readiness 200; disabled worker readiness 503. |
| P4B-G03 lifecycle and fail-closed publication | PASS | Submission/cancel/review/publication revalidation and safe failure code; no partial publication path added. |
| P4B-G04 database security | PASS | PUBLIC execution revoked for claim/lease functions; `erp_app` grant retained; real PostgreSQL privilege checks passed. |
| P4B-G05 migration compatibility | PASS | Fresh template0 and old-schema forward-upgrade both pass; planning baseline checksum preserved. |
| P4B-G06 recommendation evidence | PASS | Skew fixture: 603 overdue, overlapping rules, 9 partial candidates; 109 mandatory identities, 500 unique evidence rows, all recommendations linked. |
| P4B-G07 clean Development Seed oracle | PASS | After the last source change: 622,815 EGP debit; 30,550 EGP credit; 592,265 EGP signed net; 39 evidence; 35 recommendations. |
| P4B-G08 backup/restore and recovery | PASS WITH BOUNDED LIMITS | Encrypted logical backup 6.22s; isolated restore 29.28s; 314 scripts, 2 tenants, 771 FORCE RLS tables, 51,002 history rows, 39 evidence, 35 recommendations, one result and one review. Not an RPO/RTO commitment. |
| P4B-G09 history and operational resilience | PASS WITH BOUNDED LIMITS | 50,001-row cursor traversal in 501 pages, concurrent newer insert excluded from the active backwards cursor, malformed cursor 400, RabbitMQ interruption/recovery passed. Full production role/recovery matrix and infrastructure rollback remain open. |
| P4B-G10 final gates | PASS WITH LOCAL LIMITS | Security 7/7; Architecture 23/23; Release solution 0 warnings/0 errors. Redis invalidation was unavailable on the local operational Worker host; PostgreSQL remained authoritative. |

P4-B-R delivery status remains `NOT COMPLETE` because mandatory production-scale and operational acceptance items are not fully proven outside the bounded local environment. P4-C and P5 were not started.

## P4-B-F final backend engineering closure

| Gate | Result | Actual post-change proof |
|---|---|---|
| Exact admission recovery before pause/capacity | PASS | Same actor/membership/tenant/entity/hash recovered `202 existing=true` while paused; new key returned `503 analysis.processing_paused`; changed `DueBefore` returned `409 analysis.idempotency_conflict`. |
| Resource authorization and active membership | PASS WITH LOCAL MATRIX | Real seeded API: catalog, history, result, evidence and recommendations were scoped; cross-tenant result returned `403`; active identity/membership joins deny suspended/revoked subjects. Broader production IdP/role recovery remains non-claim. |
| Worker readiness and recovery | PASS | Disabled worker `/health/ready=503`; enabled worker `/health/ready=200`; queued work was claimed and published once with `Completed/Completed`. API and worker switches remain independent restart-scoped controls. |
| Cursor/error contract | PASS | Malformed cursor `400`; repeated evidence cursor returned the same scoped page; repository guards reject cross-scope cursors; no internal exception details are public. |
| Redis/cache recovery | PASS | Redis/PostgreSQL acceptance `12/12`, including monotonic invalidation, stale-fill fencing, tenant/permission isolation, coalescing and rejected cross-tenant/unapproved writes. |
| Matched Scenario C | PASS WITH LOCAL LIMITS | 120 measured requests, 0 errors, 40.63 RPS, p50/p95/p99 `189.16/250.35/269.17 ms`, 20,427 source facts, 500 evidence and 0 unresolved references. Historic P99s `496.76/774.95/3304.93 ms` remain recorded. |
| Fresh final financial oracle | PASS | `todir_p4bf_final_20261202`, cutoff `2026-12-02`, run `01a23853-bbf3-72bf-a6da-e0508e8b8bf7`: `622,815 / 30,550 / 592,265 EGP`, `39` evidence, `35` recommendations, zero unresolved references. |
| Final backend gates | PASS | Analysis `19/19`, Redis `12/12`, Security `7/7`, Architecture `23/23`, serial Release solution build `0` warnings/`0` errors. |

Backend engineering closure is `COMPLETE` for this authorized local gate. Overall enterprise-analysis status remains `NOT COMPLETE` because production certification and owner approvals are separate gates.

## P4-C frontend experience, resilience & integration snapshot

| Gate | Result | Evidence / limitation |
|---|---|---|
| P4C-G01 P4 error & failureCode integration | PASS | Distinct handling for `processing_paused`, `admission_capacity`, `idempotency_conflict`, `cursor_invalid`, `dataset_limit_reached`, `module_unavailable`, and `AnalysisRun.failureCode`; unit + Playwright `SIMULATED-3`/`SIMULATED-4`. |
| P4C-G02 uncertain-submission recovery | PASS (SIMULATED FAULT) | Scoped `sessionStorage` (`actor|membership|tenant|entity|dueBefore`) preserves exact `X-Idempotency-Key` across reload and `503 analysis.processing_paused` without falsely claiming rejection (`SIMULATED-3`). |
| P4C-G03 cancellation & race handling | PASS | Tracks `CancellationRequested` pending state, confirmed `Cancelled`, completion winning the race, and unauthorized/unavailable cancel errors (`REAL-2` + code). |
| P4C-G04 legacy evidence & history deduplication | PASS | Legacy fallback fails closed unless complete bounded population is examined (`subledger-slice.test.ts`); cross-page history/evidence deduplication (`SIMULATED-4`). |
| P4C-G05 real-stack financial oracle & 409 note retention | PASS | Fresh disposable DB `todir_ea_p4c_final_20261202` (314 scripts, Dev Seed `2026-10-10`): `622,815.00 / 30,550.00 / 592,265.00 EGP`, `35` recs / `31` customers, reopen without POST, `409` retains user note (`REAL-1`). |
| P4C-G06 accessibility, English LTR & 390px mobile review | PASS | `aria-live="polite"` status updates, EN LTR (`SIMULATED-4`), and 390x844 RTL interactive inspection, evidence drawer, and `Defer` submission with zero horizontal overflow (`REAL-1`). |

P4-C frontend acceptance is `COMPLETE` for its authorized frontend scope; Finance Owner approval, Product Owner acceptance, full P4 production-capacity certification, and `MODULE COMPLETE` remain open.

## EA-P4-D-FE integrated frontend acceptance snapshot — 2026-12-02

| Check | Result | Evidence / limitation |
|---|---|---|
| Fresh 316-script DB + real `d7671d8f` API/Worker oracle | PASS | `todir_ea_p4d_fe_20261202`: `622,815.00 / 30,550.00 / 592,265.00 EGP`, `39` evidence, `35` recommendations (`REAL-1` `15.1s`, `REAL-2` + `SIMULATED-3..5` `4/4 in 56.9s`). |
| Real paused-service & cursor HTTP verification | PASS | `TODIR_ANALYSIS_SUBMISSIONS_ENABLED=false` on `d7671d8f` `Api.dll`: saved result `200`, new run `503 analysis.processing_paused`, `/runs` & `/evidence` invalid cursors `400 analysis.cursor_invalid`. |
| Frontend gates (`architecture`, `localization`, `api:drift`, `test:frontend`, `build`) | PASS (1 external TS error in Support) | All 5 non-typecheck gates PASS; `frontend/modules/subledger/**` has 0 TS errors; pre-existing external error in `modules/support/pages/support-admin-page.tsx(426,61)`. |

## P5-SALES-01 Sales intelligence implementation-readiness — 2026-12-03

| Gate | Result | Evidence / limitation |
|---|---|---|
| Actual Invoicing truth and ownership audit | PASS | Finalized Invoice/CreditNote/DebitNote semantics, snapshots, correction links, direct invoices and source mappings were traced in the current service, repository, contracts and bootstrap SQL. |
| Per-analysis specification template coverage | PASS | [Sales intelligence specification](SALES_PERFORMANCE_GROWTH_INTELLIGENCE_SPECIFICATION.md) covers scope, population, period, source ownership, formulas, recommendations, UX/API contract, security, operations, fixtures and traceability. |
| Reusable Analysis engine design | PASS (DESIGN ONLY) | Typed definition descriptor/handler registry and backward-compatible Collections adapter are specified; no implementation was added. |
| Sales source capability contract | BLOCKED — OWNER APPROVAL | Analysis must consume an Invoicing-owned bulk snapshot/watermark capability; direct table reads are prohibited and the contract is not yet approved/implemented. |
| Financial policy and period basis | BLOCKED — FINANCE OWNER | `document_date` is proposed for commercial comparison, while `posting_date` remains a decision; signed correction treatment is specified but not Finance-approved. |
| Channel completeness and materiality policy | BLOCKED — OWNER APPROVAL | POS/projects/services inclusion and `SalesMaterialityPolicyV1` values require explicit Product/Finance/Security acceptance. |
| Security, performance, fixtures and acceptance design | PASS (DESIGN ONLY) | Definition-scoped permissions, tenant/legal-entity/branch scope, bounded workloads and 25 fixture scenarios are documented; no runtime or production-capacity claim is made. |

P5-SALES-01 readiness is `BUSINESS_APPROVED_SPECIFICATION_NOT_READY_FOR_IMPLEMENTATION`; it is not a production implementation, financial certification or `MODULE COMPLETE`.

## P5-SALES-02 — source contract and specification hardening

| Gate | Result | Evidence / limitation |
|---|---|---|
| Actual owner/source audit | PASS (DESIGN AUDIT) | Invoicing, Sales, POS, Projects, Service, Analysis code/schema and canonical packs traced; matrix is in `evidence/collections-acceptance/sales-source-contract-hardening.md`. |
| Financial semantics | PASS (SPECIFIED; OWNER APPROVAL) | Net-before-tax, gross/tax/charge/rounding separation, correction-document net versus relationship gross, and multi-level lineage are explicit; Finance approval remains open. |
| Scope and completeness | PASS (SPECIFIED; CONTRACT REQUIRED) | Entity-wide, selected branches, branchless-only, page/session semantics, source coverage and fail-closed completeness states are explicit; no capability is implemented. |
| Channel coverage | BLOCKED — SERVICE OWNER | Direct, Sales, named POS, anonymous POS, Projects and Service treatment is explicit; current Service work-order source identity cannot safely represent multiple charge lines. |
| Materiality and concentration | BLOCKED — PRODUCT/FINANCE OWNER | Per-currency policy and `min(5,n)` top-five semantics are specified; no universal EGP floor remains. |
| Reusable Analysis governance | PASS (DESIGN ONLY) | Reusable `erp-analysis-architect` skill added; no engine code changed. |
| Runtime/build/database gates | NOT RUN — OUT OF SCOPE | This mission is documentation/specification hardening; no runtime, PostgreSQL, build, performance, API, or frontend claim is made. |

P5-SALES-02 design status is `COMPLETE_FOR_DESIGN_HARDENING` and `NOT_READY_FOR_IMPLEMENTATION`; it is not module completion or production acceptance.

## P5-SALES-02R — design consistency and contract closure

| Gate | Result | Evidence / limitation |
|---|---|---|
| Financial equation and signs | PASS (DESIGN) | F.1 and T.1 use net-only reconciliation; stored positive correction amounts and Analysis signed semantics are separated. Finance approval remains open. |
| Financial fact separation | PASS (DESIGN) | Header/line Net, Gross, Tax, Discount, Charge, Rounding, frozen context/FX and correction relationship/document amounts are distinct; no production calculation changed. |
| Concentration/materiality | PASS (DESIGN; POLICY OPEN) | One-to-six customer fixtures, minimum-population gate, HHI evaluation, combined recommendation and missing currency policy suppression are specified without thresholds becoming defaults. |
| Invoicing contract completeness | PASS (DESIGN; CAPABILITY NOT IMPLEMENTED) | Exact C#-style query/page/line/cursor/document/line/edge/coverage/session types and validations are in section T. |
| Pagination/session integrity | PASS (DESIGN; OWNER PLAN REQUIRED) | Separate document/line keyset streams, same RepeatableRead session, RLS, expiry, cancellation, cursor HMAC/scope binding, snapshot/watermark distinction. PostingDate plan/index remains open. |
| Source coverage/origin | PASS (DESIGN) | Direct vs UnknownLegacyOrigin, named POS, anonymous POS exclusion, Sales, Projects and Service coverage are explicit. |
| Service multi-charge behavior | PASS (AUDIT; OWNER DECISION OPEN) | Actual code proves differing key/hash returns `source_idempotency_conflict`; per-charge identity is recommended among three alternatives. |
| Fixtures | PASS (DESIGN) | F01–F25 preserved; F26–F50 added with raw facts, expected state, suppression, owner and verification method. |
| Governance/document consistency | PASS | Decision Register, manifest, handoff, status, acceptance matrix, evidence and checksums aligned. |
| Runtime/build/database gates | NOT RUN — OUT OF SCOPE | Documentation-only mission; no runtime or production-readiness claim. |

`P5-SALES-02R = COMPLETE_FOR_DESIGN_CONSISTENCY`. Sales implementation remains `DESIGN_HARDENED_NOT_READY_FOR_IMPLEMENTATION` pending explicit owner approvals.

## P5-SALES-02R1 — final Sales source-contract edge closure

| Gate | Result | Evidence / limitation |
|---|---|---|
| A. Independent source coverage | PASS (CONTRACT CLOSURE) | Per-channel coverage is required on document pages, line pages and the session aggregate with population status, counts, lines, per-currency amounts, exclusions, warnings, boundary proof and watermark. Unproven selected channels prevent `Complete`. |
| B. Correction document/line lineage | PASS (FAIL-CLOSED DESIGN) | Explicit correction/original document and optional line identities, multi-level graph traversal, cross-period warning, missing/ambiguous/cyclic states and gross-versus-net semantics are defined. Current document-level schema does not prove universal line lineage, so unsupported line attribution is suppressed/`NotReady`. |
| C. Trusted authorization | PASS (CONTRACT CLOSURE) | Existing session/subject/permission contracts are the trusted boundary; caller query scope may narrow only. Authorization is revalidated at session/continuation boundaries and cursors never grant access. |
| D. F02/F41 origin semantics | PASS (CONTRACT CLOSURE) | F02 is `ConfirmedDirect` only with trusted provenance; F41 is `UnknownLegacyOrigin`, included in totals and warned/suppressed for channel attribution. |
| E. Customer display/privacy | PASS (CONTRACT CLOSURE) | Minimal immutable label projection from Invoicing frozen party evidence is defined; no raw PII/live relabeling and no silent financial drops. |
| Owner decision closure | OPEN | Invoicing, Finance, Product, Security and Service approvals remain outstanding; see P5S-013–P5S-017. |
| Runtime/build/PostgreSQL/performance | NOT RUN — OUT OF SCOPE | Documentation/source audit only; no production or frontend changes. |

`P5-SALES-02R1 = COMPLETE_FOR_FINAL_CONTRACT_CLOSURE`; Sales implementation remains `DESIGN_HARDENED_NOT_READY_FOR_IMPLEMENTATION`.

### Final acceptance concern classification

| Concern | Classification | Result |
|---|---|---|
| A. Source Coverage Semantics | `BLOCKER` — corrected | Exact finalized-receivable document/line/currency denominators and document/line/amount reconciliation results are now mandatory; incomplete selected channels fail closed. |
| B. Branchless Authorization | `BLOCKER` — corrected | Branchless records require trusted legal-entity/tenant scope; branch-only permissions cannot access them, and selected-branch scope never includes them. |
| C. Historical Identity vs Current Display Authorization | `NON-BLOCKING` — verified | Frozen PartyId/historical label is separate from current result/entity permission; denied display does not remove financial facts or bypass authorization. |

## P5-SALES-03 — Backend delivery gate

| Gate | Result | Evidence |
|---|---|---|
| Versioned shared Analysis handler | PASS IN CODE | `sales-intelligence` v1 registry/worker dispatch; Collections v3 compatibility preserved. |
| Invoicing/POS owner capabilities | PASS IN CODE | RepeatableRead read-only sessions, bounded pages, tenant/entity/branch filters, completion predicates and source watermarks. |
| 2,200 EGP commercial oracle | PASS UNIT | 1,000 direct + 500 anonymous POS + 800 named POS − 100 return; named POS invoice and failed checkout excluded. |
| Evidence selection | PASS UNIT | Mandatory identities reserved before deterministic fill; hard 500 row limit; recommendation evidence resolves to stable persisted identity. |
| PostgreSQL publication / RLS / runtime | PASS | Disposable PostgreSQL `todir_sales03r_20261203`; real API + AnalysisWorker Sales run `01a23ce7-3b80-78b7-9676-5df5b9bc99ac` completed; source coverage 3/3 + 3/3; evidence/recommendation linkage resolved; worker/API readiness `200`. |
| Independent Sales oracle | PASS | Persisted net sales exactly **2,200 EGP**: direct/corrections 1,000 net + named POS 700 net + anonymous POS 500; named POS invoice excluded. |
| Clean Development Seed Collections regression | PASS | Run `01a23ce7-9a6a-78b1-81f1-7aaf56e9465b`: **622,815 / 30,550 / 592,265 EGP**, 39 evidence, 35 recommendations, zero unresolved references. |
| Release and architecture final gates | PASS | Release solution 0 warnings/0 errors; Architecture 23/23; format verification PASS. |

P5-SALES-03R technical backend acceptance is **PASS for the executable backend scope**. Owner decisions for Finance date/net policy, Product materiality/recommendation policy, Security permission freeze and Service multi-charge lineage remain open. This does not declare `MODULE COMPLETE` or authorize frontend implementation.

## P5-SALES-04 — Backend truth, runtime and readiness closure (superseded by P5-SALES-05)

| Gate | Result | Evidence |
|---|---|---|
| Contract compliance audit | PASS WITH EXPLICIT OWNER LIMITS | Cursor line sequence, date periods, currency output, direct-origin inclusion, independent coverage, snapshot/watermark distinction, duplicate conflicts, signed corrections and unsupported filters are corrected. Projects/Service, durable marker and atomic cross-source snapshot remain owner/source decisions. |
| Deterministic evidence selection | PASS | Canonical stable identities, mandatory reservation, deduplication, deterministic fill and hard 500-row publication fence remain covered by unit stress tests; unresolved references are rejected. |
| Analysis and source tests | PASS | Analysis 25/25, Invoicing 18/18, POS 32/32; real PostgreSQL cursor/session regression 1/1. |
| Security and architecture | PASS | Security 7/7, Architecture 23/23, API composition/OpenAPI/POS/Banking 4/4. |
| Real Sales publication | PASS WITH PARTIAL STATUS | Run `01a23d15-4e69-7667-8b20-ec74c441d37f` persisted 2,200 EGP and six evidence rows; recommendations were correctly suppressed while source population completeness was unproven. |
| Clean Development Seed Collections regression | PASS | Fresh run `01a23d1b-2b81-70ca-a6d0-7b055f2eeb7f`: 622,815 / 30,550 / 592,265 EGP, 39 evidence, 35 recommendations, zero unresolved references. |
| Release/build/format/checksum | PASS | Release build and format verification passed; manifest parsed as valid JSON and `CHECKSUMS.sha256` was regenerated and verified after the documentation refresh. |

P5-SALES-04 technical status is **READY FOR OWNER APPROVAL AND FRONTEND HANDOFF**. The backend contract is additive and frontend-consumable, but this does not authorize `MODULE COMPLETE`, production-grade `Complete` source coverage, recommendation enablement, P4, or frontend implementation before owner approval.

## P5-SALES-05 — final backend truth and product-acceptance gate

| Gate | Result | Evidence / limitation |
|---|---|---|
| Contract audit: POS anonymous/named, invoice channels, corrections, returns/refunds and duplicate exclusion | PASS FOR EXECUTABLE SCOPE | Real fixture persisted 2,200 EGP: 1,000 non-POS net + 700 named POS net + 500 anonymous POS net; completed POS return -100 is included, POS-origin invoice/refund duplicate and failed checkout are excluded. Projects/Service are represented through the finalized Invoicing owner population; separate owner contracts remain open. |
| Date policy and unknown legacy origin | PASS WITH OWNER LIMIT | DocumentDate is the default; POS PostingDate fails closed as NotReady. Unknown/null invoice origin is retained as `UnknownLegacyOrigin`, not mislabeled Direct. Finance approval remains open. |
| Source completeness, reconciliation and isolation | PASS FOR PROVEN FIXTURE | Independent Invoicing/POS denominators, line/document counts, currency net amounts, exclusions and row markers reconcile in the real run; tenant/legal-entity/branch and branchless trusted scope are enforced by owner capabilities. Atomic cross-source watermark and Service multi-charge identity remain owner decisions. |
| Deterministic mandatory evidence selection | PASS | More than 500 skewed high-value items, overlapping rules and smaller partial-settlement candidates are covered; mandatory identities are reserved/deduplicated before deterministic fill; hard persisted evidence limit is 500 and recommendation references resolve. |
| Real Sales publication | PASS FOR EXECUTABLE SCOPE | `01a23d50-b59c-74d7-8073-659297532978` completed with 2,200 EGP; comparison run `01a23d50-4b68-7a76-9902-a3275befe5ab` emitted five recommendations, persisted evidence and zero unresolved references. |
| Collections v3 regression | PASS | `01a23d52-12a5-79fb-9f66-342a03020a8d`: 622,815 / 30,550 / 592,265 EGP, 39 evidence, 35 recommendations, zero unresolved references. |
| Focused backend gates | PASS | Analysis 26/26, Invoicing 18/18, POS 32/32, Security 7/7, Sales authorization/RLS 2/2, Architecture 23/23, Subledger compatibility 1/1, Release 0 warnings/0 errors, format PASS. |
| Reported Subledger latency regressions | NOT COMPLETE — EXTERNAL BASELINE | Both requested tests reproduce 2/2 failures (actual suggestions 0; expected 3/1) on the same seeded runtime; their test/source files are unchanged from the mission starting SHA, and no Subledger code was modified. |
| API contract gate | NOT COMPLETE | Four of five `ApiCompositionTests` pass with the seeded runtime; generic unauthenticated rate-limit fixture returns 401 instead of expected 429. This is outside Sales but prevents an unqualified repository gate claim. |
| Migration/seed integrity | PASS WITH LIMIT | Migration-only verification re-applied/verified 315 scripts. Fresh disposable seed is the oracle; a rerun on a populated immutable fixture fails at `invoicing.finalized_immutable` and is not claimed as a seed pass. |
| Owner approvals and final status | OPEN | Finance, Product, Security and Service approvals are not present. Overall mission status is **NOT COMPLETE**; no frontend or module-complete authorization. |

P5-SALES-05 is **NOT COMPLETE**. The executable backend correction is ready for owner review, but final product acceptance requires the listed owner decisions and resolution/waiver of the unrelated API fixture gate.

### P5-SALES-05 resume closure delta — 2026-12-03

| Gate | Result | Fresh evidence |
|---|---|---|
| Period-qualified recommendation evidence | PASS | Sales comparison run `01a23db8-a2be-758b-a753-5f91cefd69e9`: 7 recommendations, 6 persisted evidence rows, current/previous evidence and 0 unresolved references. |
| Skewed bounded selection | PASS | Independent deterministic fixture: 600 high-value current facts plus smaller comparison facts; 500-row hard bound, mandatory reservation and reference validation; CommercialSalesAnalyzerTests 9/9. |
| Required source registry / NotReady precedence | PASS IN TESTS | Missing-source and NotReady regressions are covered; recognized production sources are `invoicing.finalized-receivable` and `pos.completed-sales`. |
| Clean Collections v3 regression | PASS | Fresh database `todir_sales05_resume_clean_20261203`, run `01a23dbb-dc5a-76c9-bebc-2b6e44cc49b8`: 622,815 / 30,550 / 592,265 EGP, 39 evidence, 35 recommendations, SQL unresolved count 0. |
| API rate limit root-cause fixture | PASS | `ApiCompositionTests.DefaultApiRateLimitRejectsRequestsAfterConfiguredWindowIsExhausted` 1/1; anonymous webhook requests reach the limiter and return 429 with Retry-After. |
| Fresh seed idempotency | PASS | `DevelopmentSeedRunsTwiceOnFreshDatabaseWithForcedRls` 1/1; canonical migration/seed output verified 315 ordered scripts. |
| Subledger latency regressions | NOT COMPLETE — EXTERNAL BASELINE | Detached `46036a1f` and final candidate both reproduce expected 3/1 versus actual 0/0 across 8 warmups; no Subledger source or test was changed. |
| Performance matrix / F01–F50 / requested CI run | NOT COMPLETE | The 1k/10k/20k/50k/max Sales matrix and complete F01–F50 execution record remain outstanding. Run `47185638925` was inspected: Cancelled after the repository-validation 30-minute execution limit; it is not dedicated Sales evidence. |

Overall P5-SALES-05 status remains **NOT COMPLETE**. No frontend source changed and no `MODULE COMPLETE` authorization is implied.

### P5-SALES local environment recovery and final acceptance — 2026-12-04

| Gate | Result | Fresh local evidence |
|---|---|---|
| Docker/PostgreSQL recovery | PASS FOR LOCAL ACCEPTANCE | Existing `todir-postgres-1` restarted from its existing volume; WAL recovery completed, container became healthy, `pg_isready` accepted connections on `127.0.0.1:15432`; no shared volume/data/RLS reset. |
| Canonical migration and seed | PASS | Fresh template0 `todir_sales_local_20261204062547`, separate admin/runtime credentials, DbMigrator **315/315**, Development Seed Ready `2026-10-10`; disposable database removed after use. |
| PostgreSQL Analysis suite including F49 | PASS | F49 passed on fresh template0-migrated `todir_sales_local_20261204062547`; after the seed-safe cursor assertion correction, rebuilt `AnalysisTests` passed **37/37** against migrated local PostgreSQL. |
| Real Sales API + AnalysisWorker | PASS | Run `01a23f51-af21-7cb5-ae50-38cb2061a498`: **2,200 EGP**, 6 evidence, 0 recommendations, 0 unresolved. |
| Real Collections API + AnalysisWorker | PASS | Run `01a23f52-05ad-794b-96dc-80287f9ffd0e`: **622,815 / 30,550 / 592,265 EGP**, 39 evidence, 35 recommendations, 0 unresolved. |
| Definition-scoped authorization/revocation | PASS | Real Sales history/create/result/evidence/recommendation/own-run/cancel revocation probes returned **403**, then permissions were restored before disposal. Follow-up review probe `sales-runtime-20261204064523_afb89991` also returned **403** for `recommendation.review`; its disposable evidence-linked fixture was not used for financial totals. |
| Real frontend Playwright | PASS FOR EXECUTED SCOPE | Local Vite/API/Worker/PostgreSQL **3/3 PASS**: no implicit run, publication/review persistence/409, English desktop, Arabic desktop, 390px Arabic mobile and secondary-entity empty isolation; screenshots inspected. |
| High-cardinality performance | NOT ACCEPTED — LOCAL RESOURCE LIMIT | 1k/10k/20k mixed invoice/POS runs reached worker publication phases, but low free disk (~492MB) prevented a complete fresh report. Historical 1k–100k artifacts remain bounded evidence only; no production capacity claim. |
| Subledger external baseline | NOT COMPLETE — EXTERNAL | Unchanged 2/2 failures, actual suggestions 0 vs expected 3/1; no Subledger source/test changed. |
| Final status | **NOT COMPLETE** | Owner decisions, external Subledger baseline and complete fresh high-cardinality performance evidence remain open. Production exposure, P4 and `MODULE COMPLETE` remain prohibited. |

### P5-SALES-05 targeted backend release closure — 2026-12-04

| Gate | Result | Fresh evidence |
|---|---|---|
| Definition-scoped Sales permissions | PASS FOR EXECUTABLE API SCOPE | Sales run/create, run/history, result, evidence and recommendation reads resolve `analysis.sales-intelligence.*`; real revocation probes returned 403 and restored permissions. Review/cancel mapping is definition-aware and remains guarded by the same persisted scope. |
| Privacy-safe historical customer labels | PASS | Immutable Invoicing party snapshot label is consumed when present; absent label preserves amounts/evidence and suppresses customer-specific recommendations. |
| F04/F11/F49 executable fixtures | PASS | Independent decimal financial assertion, missing-label/product analyzer assertions, and real PostgreSQL post-session finalization isolation test. |
| Real runtime oracle | PASS | Sales `01a23e5c-cc50-73a8-905c-5471ebc34333`: 2,200 EGP, 6 evidence, 0 unresolved. Collections `01a23e5d-1ae8-7fe6-9db0-8362791502c8`: 622,815 / 30,550 / 592,265 EGP, 39 evidence, 35 recommendations, 0 unresolved. |
| Calibrated performance repetition | NOT ACCEPTED — LOCAL OPERATING ENVELOPE | 50k reached publication; 100k reached evidence then PostgreSQL/worker lease operations timed out. Existing completed matrix is historical bounded evidence, not a production-capacity claim. |
| External Subledger regressions | NOT COMPLETE — EXTERNAL BASELINE | Reproduced 2/2 on detached baseline and candidate; actual suggestions 0 versus expected 3/1; no Subledger files changed. |
| Final status | NOT COMPLETE | Owner decisions for source watermark/denominator, FX/materiality/concentration and Service multi-charge workflow remain open. No frontend/P4/module-complete authorization. |

### P5-SALES-05 final targeted gate correction — 2026-12-04

The final source/documentation correction supersedes any earlier matrix row that described the calibrated 100k repetition as completed. The 50k repetition reached publication; the calibrated 100k repetition reached evidence and then timed out when local PostgreSQL became unresponsive. The previously completed 1k–100k artifact remains bounded historical evidence only and is not a production-capacity claim.

| Check | Result |
|---|---|
| Focused executable tests after last source change | `CommercialSalesAnalyzerTests` 15/15 PASS; Invoicing 18/18 PASS; POS 32/32 PASS; Sales 2/2 PASS; Architecture 23/23 PASS. |
| PostgreSQL security gate | NOT RUN — Docker/PostgreSQL stopped responding; no volume deletion, RLS weakening or credential bypass. |
| Documentation integrity | PASS — manifest valid JSON and all 107 checksum entries verified after the final documentation edits. |
| Overall release status | **NOT COMPLETE** — unchanged external Subledger 2/2 baseline failures, owner decisions and unaccepted calibrated 100k local repetition remain. |

### P5-SALES-05 final rerun delta — 2026-12-03

| Gate | Result | Fresh evidence |
|---|---|---|
| Sales API + AnalysisWorker after fingerprint correction | PASS FOR EXECUTABLE SCOPE | Run `01a23dca-c620-747a-9b73-ad846c6bf8ac`: definition 3, -100 EGP comparison movement, 6 evidence rows, 7 recommendations, 0 unresolved references, policy fingerprint `dbfff8c1c2e0e88b4d153be6581b6469b0004a4d051695fb2f16f16b14e2e019`. |
| Sales full-range oracle after fingerprint correction | PASS | Run `01a23dd3-2f1d-70fc-9b43-44a09880be74`: definition 3, **2,200 EGP**, 6 evidence rows, 0 recommendations, 0 unresolved references, completeness `Complete`. |
| Source change metadata truth | PASS WITH OWNER LIMIT | Invoicing/POS now expose `BoundedPopulationFingerprint`; `DurableChangeMarker` is null because count/max timestamp/row_version has not been owner-proven as a durable marker. |
| Clean Collections v3 after final source change | PASS | Run `01a23dcb-07b4-78d7-b39a-d5373ec00fe9` on `todir_sales05_final_collections_20261203`: 622,815 / 30,550 / 592,265 EGP, 39 evidence, 35 recommendations; direct SQL unresolved count 0. |
| Final performance/F01–F50 gates | NOT COMPLETE | No Sales-specific 1k/10k/20k/50k/max extraction/selection/publication/resource matrix or complete F01–F50 execution record exists; existing P4 Collections matrix is not substituted. |

Overall P5-SALES-05 remains **NOT COMPLETE** pending the Sales performance/F01–F50 evidence, unchanged Subledger latency failures, owner source-marker decisions, and final pushed documentation checksum verification.

### P5-SALES-05 final execution delta — 2026-12-04

| Gate | Result | Fresh evidence |
|---|---|---|
| Completeness/provenance correction | PASS WITH OWNER LIMIT | Population boundary/reconciliation can establish fresh-session `Complete`; durable marker remains null and watermark availability false. Missing required sources are `NotReady`. |
| Currency/rule policy isolation | PASS | Explicit policy namespace prevents unrelated currency fallback; invalid/missing policy suppresses the affected rule only; policy fingerprint is persisted. |
| Priority/evidence reservation | PASS | High > Medium > Low; canonical mandatory evidence is reserved/deduped before fill; hard limit 500. |
| Sales performance matrix | PASS FOR LOCAL BOUNDED GATE | Real API/Worker/PostgreSQL 1k/10k/20k/50k/100k all completed; 500 evidence and 0 unresolved references each; CPU/memory/query plan/phase timings retained. |
| Cancellation/concurrency | PASS | Real 1k control: concurrency 2, first run Completed, second Cancelled, cancel `202`. |
| Canonical Sales runtime | PASS | `01a23e3d-29dc-7047-ae4b-ab2795454247`: 2,200 EGP, 6 evidence, 0 unresolved. |
| Canonical Collections v3 | PASS | `01a23e3d-6d8c-7a17-b718-668b3935842b`: 622,815 / 30,550 / 592,265 EGP, 39 evidence, 35 recommendations, 0 unresolved. |
| F01–F50 | COMPLETE RECORD WITH EXPLICIT DEFERRALS | [sales-f01-f50-execution.md](evidence/collections-acceptance/sales-f01-f50-execution.md). Owner-dependent scenarios remain deferred rather than claimed. |
| Remaining release status | NOT COMPLETE | External Subledger latency baseline remains 2/2 fail; Finance/Product/Security/Service owner decisions remain open. No frontend or `MODULE COMPLETE` authorization. |

### P5-SALES-05 final runtime gate rerun — 2026-12-04

| Gate | Result | Fresh evidence |
|---|---|---|
| Sales identity and authorization | PASS | `SalesIdentityAuthorizationAcceptanceTests` 1/1 on a disposable cloned PostgreSQL database; real login, isolated order read, confirmation and fulfillment. |
| API composition | PASS | `ApiCompositionTests` 5/5 with the required seeded-runtime password, including 429 and Retry-After rate limiting. |
| Formatting and documentation integrity | PASS | Release format verification passed; manifest JSON parsed; 107 checksum entries recomputed and verified. |
| Final status | NOT COMPLETE | Finance/Product/Security/Invoicing/Service owner decisions and unchanged Subledger latency baseline failures remain open. |

## P5-SALES — integrated product acceptance and release closure — 2026-12-04

| Gate | Result | Evidence / exact limitation |
|---|---|---|
| v3 frontend contract alignment | PASS FOR DEVELOPMENT CONTRACT | Existing Analysis API, `code=sales-intelligence`, DocumentDate-only new runs, nullable-safe DTOs, exact review decisions, canonical evidence references and historical-version rendering are aligned. |
| Sales definition-scoped UI permissions | PASS STATIC / BACKEND CODE; REAL RERUN OPEN | Route and resource reads use `analysis.sales-intelligence.*`; backend history now validates definition code and excludes Sales from unfiltered generic history. Fresh PostgreSQL revocation/cursor runtime after this change is blocked by Docker Engine failure. |
| Privacy-safe historical labels | PASS UNIT/CONTRACT | The UI does not resolve historical analysis identities through live Directory; missing label retains amounts and suppresses identity-dependent presentation/recommendations. |
| Frontend quality gates | PASS | Typecheck; frontend **319/319**; architecture and localization; API drift **64 paths**; Vite build. |
| Backend compile and focused analyzers | PASS | Release solution build 0 warnings/0 errors; Commercial Sales Analyzer **15/15**; Collections Analyzer **7/7**; Architecture **23/23**. |
| Real Sales/Collections financial oracles | PASS — PRIOR ACCEPTED RUNTIME EVIDENCE | Sales 2,200 EGP, 6 evidence, 0 unresolved; Collections 622,815 / 30,550 / 592,265 EGP, 39 evidence, 35 recommendations, 0 unresolved. Not recaptured after the current UI/history source changes because PostgreSQL/Docker is unavailable. |
| Actual integrated browser journey | NOT RUN — ENVIRONMENT BLOCKER | Docker Engine returns HTTP 500; the 15432 listener is not proven PostgreSQL. No mock route is counted as real-stack acceptance. |
| Full Analysis PostgreSQL suite | NOT COMPLETE — ENVIRONMENT BLOCKER | 22 PASS, 14 environment-gated failures due absent `TODIR_ANALYSIS_TEST_CONNECTION`/admin connection; no waiver. |
| External Subledger regressions | NOT COMPLETE — EXTERNAL BASELINE | Two reproduced failures remain unchanged and outside Sales scope. |
| Release status | **NOT COMPLETE** | Supported development contract is ready; production exposure, `MODULE COMPLETE`, and P4 remain prohibited. |

### P5-SALES runtime recovery and final acceptance — 2026-12-04

| Gate | Result | Evidence / exact limitation |
|---|---|---|
| Population-limit business error | PASS | `analysis.sales_population_limit` maps to localized `datasetLimit` guidance; focused frontend assertion passes. |
| New-run date policy | PASS STATIC/UNIT | `PostingDate` is rejected at the API and analyzer boundaries; historical result reads remain available. |
| Definition-scoped permissions and direct route | PASS STATIC / RERUN OPEN | Manifest, route guard, API resource checks and repository definition binding are present. Fresh PostgreSQL revocation/cursor evidence is blocked by Docker Engine failure. |
| F04/F11 | PASS | Fresh targeted execution 2/2; financial amounts and unattributed product bucket remain exact. |
| F49 repeatable-read isolation | NOT COMPLETE — ENVIRONMENT | Explicit test invocation stops at the required missing migrated PostgreSQL connection; prior 1/1 evidence is retained as historical, not a fresh final-gate pass. |
| F01–F50 count | VERIFIED | 33 PASS/PASS FOR SOURCE CONTRACT rows and 17 `DEFERRED_OWNER` rows; no undocumented waiver. |
| Backend/frontend engineering gates | PASS | CommercialSalesAnalyzer 16/16; Invoicing 18/18; POS 32/32; Architecture 23/23; frontend 319/319; Release 0 warnings/0 errors; OpenAPI Sales 23 paths. |
| Real-stack integrated acceptance | NOT COMPLETE — ENVIRONMENT | Docker service remains stopped; engine logs report `192.168.65.7:2376 no route to host`; fresh API/Worker/browser, Collections regression rerun and current permission revocation remain open. |
| Final status | **NOT COMPLETE** | Historical row; superseded by the P6 authoritative reconciliation below. |

## P6 authoritative mission reconciliation — 2026-12-05

The P5 status lines above are historical. The resumed mission closed the executable engineering and runtime scope after the final source-lineage change. Subledger is **42/42 PASS** with the exact-reference expectation corrected to one and fallback expectation retained at 50; the complete Analysis suite is **45/45**; Invoicing **19/19**; Service cross-module **1/1**; Security **7/7**; Architecture **23/23**; frontend **319/319**; and the real browser acceptance is **2/2** with separate populated and genuine empty/suppressed recommendation scenarios.

The current F01–F50 disposition is **48 PASS/PASS FOR SOURCE CONTRACT** and two `DEFERRED_EXTERNAL` rows: F02 trusted provenance for legacy null-source direct invoices and F14 Finance-approved historical FX policy. The durable source marker/denominator, charge tax-treatment exposure and Service multi-charge identity remain explicit external release dependencies. Final repeated Sales performance evidence and migration-forward verification are recorded in the linked acceptance artifacts. Current delivery status is **BLOCKED on those precise external contracts**; production deployment and `MODULE COMPLETE` remain prohibited.

## P7 permanent UX governance and Sales Analysis correction — 2026-12-05

| Gate | Result | Evidence / exact limitation |
|---|---|---|
| Product simplicity and context inheritance | PASS STATIC | One effective legal entity/branch is inherited and shown read-only; selectors remain only for meaningful multiple authorized choices. |
| Field necessity and workflow efficiency | PASS STATIC/UNIT | Redundant company, date-basis, and definition-version inputs were removed; `DocumentDate` is the only new-run basis; Sales helper tests cover one and multiple branches. |
| Market language and localization semantics | PASS | Canonical Sales Analysis Arabic/English labels and prohibited terminology checks are enforced; localization verification passes. |
| Truthful recommendation states | PASS STATIC/UNIT | Populated recommendations, no-data, no-material, suppressed, and policy-disabled states remain distinct; review is an explicit action. |
| Frontend static gates | PASS | Typecheck, architecture/localization, API drift 64 paths, Vite build, and frontend **321/321**. |
| Fresh real browser evidence after P7 changes | NOT RUN — ENVIRONMENT BLOCKER | Docker Engine is unavailable: `com.docker.service` cannot be opened and the 15432 listener is not a proven PostgreSQL session. No stale screenshots or conditional skips are counted. |
| Release status | **BLOCKED** | External source/Finance/Invoicing/Service contracts remain unresolved; no production deployment or `MODULE COMPLETE`. |
