# Current status

## Inventory Intelligence Product UX correction — 2026-12-15

**Authoritative disposition:** `READY FOR EXPLICIT PRODUCT OWNER VISUAL ACCEPTANCE` for the bounded persisted-projection and presentation correction. The final evidence is [here](evidence/inventory-intelligence-projections-20261215/acceptance.md). Visual refinement baseline: `fa9c3188c426b15b105ddd44a33689220501b195`; the tested frontend change-set snapshot is pinned by SHA-256 in the manifest and acceptance record.

The final affected run passed focused analyzer tests **28/28** (retained from the unchanged backend), frontend unit tests **7/7**, TypeScript, frontend architecture and localization, Vite production build, and real-stack Playwright **2/2** against 346 ordered migrations, canonical Development Seed, real PostgreSQL/API/AnalysisWorker/Vite. API and AnalysisWorker Release builds remain valid from the immediately preceding accepted backend candidate; this visual task changed no backend files. The final browser run recorded persisted result `01a27abf-a4db-7086-bdf5-8c7476399185`, authorized entity-wide financial summary **37.25 EGP**, and the existing cancellation, failed refresh, scope, review and revocation runs. Fifteen populated Arabic/English desktop/mobile and state screenshots were refreshed and inspected. The availability table, localization and expiry classifications received explicit visual and browser assertions.

Financial formulas, owner-source contracts, authorization rules, and operational workflows did not change. The Analysis saved-result contract gained additive, backward-compatible persisted presentation projections. Previously accepted underlying Analysis/Inventory/Sales/Ledger evidence remains valid and was reused. Human Product Owner visual approval remains outstanding; production exposure and `MODULE COMPLETE` are not claimed. This section supersedes earlier same-day UX candidate records for this presentation scope only.

## Inventory Intelligence implementation — 2026-12-15

**Authoritative disposition:** `READY FOR EXPLICIT PRODUCT OWNER REVIEW` for the bounded Inventory Intelligence correction assignment. Engineering evidence is [recorded here](evidence/inventory-intelligence-20261215/acceptance.md). The tested source/evidence tree is `acedf437a8a0ef0e501b54042522e3c76bb2999a`.

Final local results are Analysis **73/73**, Inventory **47/47**, separate focused Inventory read and exact depleted-lot owner-source oracles **1/1 each**, Sales **2/2**, real browser **2/2**, API and AnalysisWorker Release builds **0 warnings/errors**, plus the exact Ledger broker-recovery retest **1/1** after the grouped campaign's broker-disabled run. The lot fixture verified Lot A 100 received/100 issued/zero remaining, Lot B 50 remaining, and product activity exactly 100. The measured seeded read path executed 7 owner-source commands, including one activity aggregate and one activity-population count, with a captured two-movement `EXPLAIN ANALYZE` plan at 0.340 ms execution. The real-valued Sales return oracle reconciled 0.4 + 0.6 returned units and 1.6 + 2.4 EGP to one returned unit and 4 EGP carrying value, with two balanced posted journals and replay protection. The live inventory carrying-value oracle reconciled to **21.25 EGP**. Ten final real-stack screenshots are captured and inspected.

No known material blocker remains within this bounded correction assignment. Historical stock/FX, warehouse-level carrying-value allocation, unsupported supplier arrival dates, and unapproved slow-movement thresholds remain suppressed or deferred. Live optional-source outage and production capacity are not claimed. Product Owner review, operational approval, production certification, and `MODULE COMPLETE` remain separate and outstanding. The dated Inventory Intelligence note below is historical and superseded by this disposition. P5 Sales records below remain historical for their own assignments.

## Final Product/UX acceptance package — 2026-12-08

**Authoritative status:** `READY_FOR_EXPLICIT_PRODUCT_OWNER_APPROVAL` (local non-production evidence only).

The confirmed Product/UX findings are corrected at the shared shell, Sales and Collections owners. Fresh local real-stack evidence is recorded in [product-ux-acceptance-20261208.md](evidence/collections-acceptance/product-ux-acceptance-20261208.md). Sales Playwright passed **3/3** and Collections Playwright passed **5/5** after the last relevant source correction. Fresh screenshots and matching API/AnalysisWorker logs are under `artifacts/analysis-acceptance/product-ux-20261208/`.

- Shared navigation renders English labels in English mode while preserving Arabic business data.
- History shows inclusive analyzed periods, authorized branch scope and execution dates.
- Presets/custom dates are explicit and do not auto-run analysis.
- Sales/Collections market language removes internal version/rule wording and labels recommendation amounts as observed advisory amounts, not guaranteed savings.
- Mobile context is visibly discoverable, named, keyboard-focusable where interactive and free of horizontal overflow.
- Sales publication `01a254cc-761b-7aec-bfea-2d7bdec355d4`: **2,200 EGP**, 7 evidence, zero unresolved references.
- Collections publication `01a254cd-7e73-7760-ad06-2cdee0922060`: **622,815 / 30,550 / 592,265 EGP**, 39 evidence, 35 recommendations, zero unresolved references.
- Final Sales populated publication `01a254f4-467c-7b7a-a3d5-f50288c599fb`: **2,200 EGP**, 7 evidence, 3 current-policy recommendations, zero unresolved references; cancellation companion `01a254f4-5cfd-7dfc-aaf0-34319925d486` remained cancelled with no result resources.
- The complete Analysis suite passed **46/46**, including all 16 PostgreSQL integration cases, after recovering separate local runtime and admin connections. Snapshot filters, branch scope, authorization, pagination, repeatable-read extraction and backward compatibility passed; no volume reset, credential bypass or RLS change was used.
- The historical five-recommendation fixture remains historical evidence. The final source oracle is unchanged; the current policy publication supports three recommendations and serializes no historical rule-candidate list that would justify reconstructing two additional rows.

Frontend `321/321`, architecture/localization, typecheck, API drift `64 paths`, release controls `73/73`, frontend build, backend Release build (`0/0`) and backend Architecture `23/23` are PASS. Explicit Product Owner approval remains outstanding; production exposure and `MODULE COMPLETE` remain prohibited.

The prior backend closure section and all older environment-blocked statements below are historical records and do not override this current Product/UX status.

## Final backend engineering closure — 2026-12-08

**Authoritative status:** `READY_FOR_FINAL_HUMAN_ACCEPTANCE`.

This section supersedes stale performance and Subledger wording below for the current gate. The mission started from `6c98b9f24929029e9b1cc142ffb26bb8fb8dd0bd`.

- Invoicing finalization now uses set-based immutable snapshot persistence and one atomic lifecycle/artifact batch while preserving snapshot-before-finalized ordering, financial validation and rollback.
- The unchanged 20-line p95 gate passed on five fresh disposable PostgreSQL runs: `258.6ms`, `276.1ms`, `266.1ms`, `267.6ms`, and `268.2ms` (`30` samples each; zero errors; target `<=300ms`).
- Final focused gates are green: Analysis `46/46`, FinanceBase `35/35`, Service `5/5`, Invoicing unit `20/20`, POS `32/32`, clean Subledger `42/42`, Security `7/7`, Architecture `23/23`, Invoicing API `16/16`, and Release build `0 warnings/0 errors`.
- The accepted Sales and Collections financial oracles remain unchanged: Sales `2,200 EGP`; Collections gross debit `622,815 EGP`, open credit `30,550 EGP`, signed net `592,265 EGP`, `39` evidence, `35` recommendations, and zero unresolved references.
- No frontend code changed. The backend is technically ready for final human Product/UX acceptance; production exposure, P4 expansion and `MODULE COMPLETE` remain prohibited until that approval.

Fresh commands and measurements are recorded in [sales-final-engineering-closure-20261207.md](evidence/collections-acceptance/sales-final-engineering-closure-20261207.md). Historical `NOT COMPLETE` and environment-blocked statements below are retained as historical records only.

## Authoritative continuation state — 2026-12-07

**Status:** `NOT COMPLETE`.

The continuation from `b316bf6359de228a7889fbeb95206c910175f968` implemented the delegated Invoicing provenance, immutable FinBase rate-purpose/FX guard, source-owned durable markers, Service charge-scoped identity, correction idempotency separation, and privacy-safe recommendation labels. Fresh local evidence is recorded in [sales-continuation-closure-20261207.md](evidence/collections-acceptance/sales-continuation-closure-20261207.md).

- Analysis `46/46`, FinanceBase `35/35`, Service cross-module `2/2`, real browser `2/2`, and Release build `0 warnings/0 errors` passed after the final source change.
- The real Collections v3 runtime rerun `01a251d4-6d63-7afe-a2ff-25ab2a19957c` retained `622,815 / 30,550 / 592,265 EGP`, `39` evidence, `35` recommendations and `0` unresolved references.
- The real Sales browser run retained the current-period oracle `2,200 EGP` (`500 AnonymousPos + 700 NamedPos + 1,000 UnknownLegacyOrigin`) and verified review, idempotency, cancellation, history/entity isolation, permissions, Arabic RTL, English LTR and mobile overflow.
- The only Invoicing API failure was a local performance assertion: 20-line finalization p95 `409.4ms` versus the test target `300ms`; the functional cases passed `15/15`.

The two Subledger defects remain separately classified external baseline failures. No production exposure, P4 work, or `MODULE COMPLETE` claim is authorized. Explicit human Product/UX acceptance is still absent.

**Status:** `NOT COMPLETE`; the backend correction and local recovery evidence are verified, but mandatory production-readiness evidence remains bounded/local and finance-owner approval is outstanding.  
**As of:** 2026-12-04  
**Branch / commit:** `dev` / local acceptance baseline freeze starts from `ea464c289273ffe106ebae290a33c5bb37658a3f`; exact pushed SHA is reported at delivery.

## Final verification checkpoint — 2026-12-04

- The dedicated Subledger PostgreSQL latency probe passed **4/4** after aligning the exact-reference assertion with the approved deterministic contract: exact reference first, then oldest-due fallback until the source amount is covered. The historical failures against a non-performance database remain unaccepted evidence; no production Subledger code changed.
- The Sales real-stack browser acceptance passed **1/1** after the test accepted the governed zero-recommendation outcome when the complete bounded population produces no material policy trigger. The run reconciled **2,200 EGP** (`AnonymousPos=500`, `NamedPos=700`, `UnknownLegacyOrigin=1,000`), evidence bounds, idempotency, cancellation, legal-entity isolation, Arabic RTL, English LTR and 390px mobile overflow checks. Fresh screenshots were inspected.
- Final gates after the last source change: root/frontend typecheck PASS; frontend architecture/localization PASS; generated-client drift **64 paths PASS**; frontend tests **319/319 PASS**; Vite build PASS; backend Release solution build **0 warnings/0 errors**; release-gate controls **73/73 PASS**; `git diff --check` PASS.

Status remains **NOT COMPLETE**. The 17 owner-deferred F01–F50 decisions and fresh high-cardinality capacity evidence remain open; the historical Subledger baseline is not converted into a production-capacity claim. Production exposure, P4 and `MODULE COMPLETE` remain prohibited.

## Local acceptance baseline freeze — 2026-12-04

The accepted non-production Sales baseline is now frozen at a **10,000 total-run fact limit**. Tracked `backend/appsettings.json` sets `TODIR_SALES_ANALYSIS_MAX_FACTS=10000` (the local Development override matches it); the environment variable remains configurable, and the analyzer clamps supplied values to its governed safety range. The default-limit regression rejects 10,001 facts with `analysis.sales_population_limit`, proving the effective default. The prior 100,000-boundary artifacts remain historical diagnostics only and are not accepted capacity.

- Complete Analysis suite: **39/39 PASS** on disposable `todir_sales_analysis_freeze_20261204`, with separate `erp_app` runtime and `postgres` admin connections; canonical migration/seed completed **315 scripts** and `Development Seed Ready (2026-10-10)`.
- F01–F50 reconciliation: **32 direct executable PASS**, **1 source-contract-only (`F06`)**, and **17 `DEFERRED_OWNER`** (`F02,F05,F09,F14,F19,F20,F28,F31–F36,F40,F44,F45,F50`). No unexecuted financial scenario is counted as a runtime pass.
- Non-production isolation remains verified by the real browser run at `/sales/analysis/intelligence` and backend resource probes: the wrong legal-entity header could not read the run, result, evidence or recommendations; the route uses definition-scoped Sales permissions.
- The two Subledger defects remain a separate external baseline record; repository gates are preserved and no production Subledger code was changed.

The authoritative current state remains **NOT COMPLETE** for release: deferred/owner-governed capabilities and the external Subledger defects remain open. Production exposure, P4 and `MODULE COMPLETE` remain prohibited.

## Final local scope closure — 2026-12-04

The bounded remaining work is now executed locally and recorded below. Docker/PostgreSQL was healthy; free C: disk was approximately 1.96 GB before disposable runs. No shared volume, business database, credential or RLS policy was reset.

- The analyzer now enforces one configurable total-run fact budget across both periods and all sources (`TODIR_SALES_ANALYSIS_MAX_FACTS`, supported local default 10,000; bounded 1..1,000,000). The focused regression passed **18/18** and the complete Analysis suite passed **39/39** on the disposable freeze database.
- Historical mixed-channel workload artifacts at generated invoice documents **1,000 / 5,000 / 10,000** recorded **1,056 / 5,252 / 10,497** facts under the former 100,000 setting; they remain diagnostic only. The frozen supported setting is 10,000 facts, so the 10,497-fact row is not accepted under the current limit and no capacity claim is made.
- The real browser test passed **1/1** and additionally verified history, same-key idempotency replay, cancellation, legal-entity history isolation and direct resource isolation. The backend now enforces the legal-entity header on run, review and direct run-resource access.
- F01–F50 dispositions distinguish executable financial/rounding/lineage/privacy/evidence checks, explicit historical FX and durable-change-tracking deferrals, `UnknownLegacyOrigin` for unproven historical origin, and the separately governed Service multi-charge dependency. The two external Subledger failures remain separately classified.

Status remains **NOT COMPLETE**: external Subledger regressions, explicit owner/governance dependencies and production-scale capacity evidence remain outside this bounded local closure. Production exposure, P4 and `MODULE COMPLETE` remain prohibited.

## Current local acceptance follow-up — 2026-12-04

The remaining local acceptance gates were executed on disposable PostgreSQL clones after the Docker/PostgreSQL recovery. This supersedes the earlier environment-blocked statements for the specific gates below; historical records remain retained and labelled.

- PostgreSQL Analysis: focused cursor/F49 proof **2/2 PASS** on `todir_sales_acceptance_f49_20261204`; full Analysis PostgreSQL suite **37/37 PASS** on `todir_sales_analysis_suite_20261204`. Both databases were disposable and dropped after execution.
- Real Sales API/AnalysisWorker publication: run `01a2407d-eee3-7b97-bd13-af50045bdfd7` **Completed** with **2,200 EGP**, channels `AnonymousPos=500`, `NamedPos=700`, `UnknownLegacyOrigin=1,000`, **7 evidence**, **5 analyzer-generated recommendations**, **0 unresolved references**, and one persisted `Accepted` review. The comparison fixture was committed through the normal invoice lifecycle; no recommendation row was manually inserted.
- Real Sales browser: `sales-intelligence-real-stack.spec.ts` **1/1 PASS** against local Vite/API/PostgreSQL/AnalysisWorker with no mocked auth or financial responses. It covered no implicit run, explicit run, exact API reconciliation, evidence linkage, recommendation review, Arabic RTL desktop, Arabic 390px mobile, English LTR desktop and no mobile horizontal overflow. Fresh screenshots were inspected.
- Collections v3 remains the approved regression oracle: **622,815 EGP** gross debit, **30,550 EGP** open credit, **592,265 EGP** signed net, **39 evidence**, **35 recommendations**, **0 unresolved references**; no expected value was changed.
- No new high-cardinality performance certification is claimed. Historical bounded 1k–100k evidence remains local/non-production; the recent recovery attempt reached publication phases at 1k/10k/20k but stopped before a complete report under low-disk pressure. No Docker prune, volume deletion or shared database cleanup was performed.

Status remains **NOT COMPLETE**. The unchanged external Subledger 2/2 regressions, 17 owner-deferred F01–F50 rows and complete fresh high-cardinality performance certification remain release blockers. Production exposure, P4 and `MODULE COMPLETE` remain prohibited.

## What is true now

- P0 runtime, security and local-performance evidence remains closed in `evidence/p0/`. It is historical evidence and a local baseline, not production-capacity certification.
- Planning is now an implemented L4 business module with a manifest, schema ownership, API/worker-side registration in the API host, 14 read-only owner fact providers, lifecycle controls, and its own backend closure evidence. The old statement that Planning has no runtime owner is superseded.
- The current operational Worker is one host containing existing outbox, scheduled, integration and maintenance workloads. It does not contain an Analysis job role and it must not receive heavy Analysis work during P2.
- P2 implementation is authorized for Collections Hygiene. The Analysis foundation, separate worker, canonical migration/seed path, HTTP/browser runtime smoke, reliability evidence and bounded platform performance evidence are recorded in `evidence/collections-acceptance/`.
- Subledger owns party open-item, application, settlement and aging truth. Collections/dunning is a separate future business boundary; the recommended pilot is analysis over approved Subledger read capabilities, not a duplicate collections case system.
- P3 verification now uses Analysis definition version 3. Gross open/due/overdue debit, open credit and signed net open/due positions are separate fields; a negative signed position is not presented as ordinary collectible debt. Due and overdue are derived from the requested cutoff while extraction includes all bounded current open receivable items.
- Multi-page extraction now uses one bounded PostgreSQL `RepeatableRead`, read-only snapshot across every `(due_date,id)` page. Directory identity is read afterward through its owner capability and is explicitly not claimed to be atomically consistent with Subledger.
- Party labels come from a tenant/legal-entity-visible Directory capability. Evidence and recommendations retain party/source provenance and rule metadata. Recommendations remain advisory and do not create collections, payment, ledger, or dunning actions.
- Cash collection KPIs, bank-reconciled balances, historical knowledge-time reconstruction, and branch-scoped extraction are not claimed: no approved owner capability exists for cash proof, source state is current-only, and the existing branch contract rejects unsupported scope.
- The closure correction keeps run-status authorization separate from result, evidence and recommendation authorization; history access no longer grants access to protected result resources. Completed evidence and recommendation explanations now carry Arabic and English variants, while the normal UI shows business freshness (`publishedAt`) instead of the internal source watermark.

## P5-SALES-05 final backend/product acceptance closure — 2026-12-03

Status: **NOT COMPLETE**. The P5-SALES-05 correction is implemented and real-stack verified for Sales plus a fresh Collections oracle, but the complete closure mission remains open because the two required Subledger latency regressions reproduce on both the detached starting baseline and final candidate, and the requested bounded performance matrix has not been executed in this resume. No frontend source changed.

- Sales definition `sales-intelligence@3` defaults to `DocumentDate`; POS `PostingDate` is rejected fail-closed because no owned posting-date contract exists.
- Real API + AnalysisWorker Sales full-range rerun `01a23dd3-2f1d-70fc-9b43-44a09880be74` persisted exactly **2,200 EGP**, 6 evidence rows, 0 recommendations and 0 unresolved references after the bounded-fingerprint correction; comparison run `01a23dca-c620-747a-9b73-ad846c6bf8ac` persisted **-100 EGP**, 7 recommendations and 0 unresolved references. The source metadata now exposes a bounded population fingerprint and does not claim a durable marker.
- The independent skew regression now uses 600 high-value current facts plus smaller previous-period/customer facts; it proves both periods survive mandatory reservation, hard 500 admission and persisted-reference validation. Missing-source and NotReady-precedence regressions are also covered.
- A new clean canonical seed database `todir_sales05_final_collections_20261203` passed 315/315 migration scripts and the real Collections v3 run `01a23dcb-07b4-78d7-b39a-d5373ec00fe9` returned exactly **622,815 / 30,550 / 592,265 EGP**, 39 evidence rows, 35 recommendations and 0 unresolved persisted evidence references by SQL.
- Focused final tests: Analysis 29/29, CommercialSalesAnalyzerTests 9/9, Invoicing 18/18, POS 32/32, Architecture 23/23, Security 7/7, Sales authorization/RLS 2/2, API rate-limit 1/1, Release build 0/0 and format PASS. The two requested Subledger latency regressions were run on detached baseline `46036a1f` and final candidate and remain 2/2 failures with actual suggestion counts 0 versus expected 3/1. The fresh-database seed idempotency regression passed 1/1.

Remaining closure gates: run the requested 1k/10k/20k/50k/max Sales performance matrix and complete the F01–F50 evidence reconciliation; resolve or formally isolate the unchanged Subledger latency defect; and complete final pushed SHA/checksum verification. CI run `47185638925` was inspected and is Cancelled at the 30-minute repository-validation limit, so it is not dedicated Sales evidence. Service multi-charge identity and any owner-scoped source limitations remain explicitly bounded. Do not authorize frontend implementation or `MODULE COMPLETE` from this status.

## P5-SALES-05 targeted backend release closure — 2026-12-04

The targeted correction is implemented from starting SHA `6a3236bace369d021183087095dc914090d86260`. Sales permissions are now definition-scoped in the actual API path, with seed/manifest coverage and real revocation probes returning 403 for run/result/evidence/recommendation reads. Invoicing Analysis facts now carry an immutable historical party label when the frozen party snapshot provides one; missing label suppresses customer-specific recommendations without dropping financial amounts.

Fresh executable evidence: CommercialSalesAnalyzerTests 15/15; F49 PostgreSQL RepeatableRead fixture 1/1; Invoicing 18/18; POS 32/32; Sales 2/2; Architecture 23/23; Release solution build 0 warnings/0 errors. Real API/Worker Sales run `01a23e5c-cc50-73a8-905c-5471ebc34333` = 2,200 EGP, 6 evidence, 0 unresolved; real Collections run `01a23e5d-1ae8-7fe6-9db0-8362791502c8` = 622,815 / 30,550 / 592,265 EGP, 39 evidence, 35 recommendations, 0 unresolved. Security integration remains environment-gated because the local PostgreSQL container stopped responding.

The calibrated 50k/100k repetition is not accepted as a pass: 50k reached publication phases, while 100k reached evidence and then exhausted the local PostgreSQL operating envelope before lease/publication completion. The harness was corrected to report actual invoice/POS documents, lines and facts with source/period bounds. Existing completed 1k–100k evidence remains local bounded historical evidence only.

Status remains **NOT COMPLETE**. Remaining blockers are the unchanged external Subledger latency failures (2/2, actual 0 versus expected 3/1), source watermark/denominator and Service multi-charge owner approvals, and the unaccepted 100k local performance repetition. No frontend code was changed, no P4 work started, and `MODULE COMPLETE` is not authorized.

## P5-SALES-01 Sales intelligence implementation-readiness — 2026-12-03

Status: `BUSINESS_APPROVED_SPECIFICATION_NOT_READY_FOR_IMPLEMENTATION`. The backend-only readiness review is recorded in [SALES_PERFORMANCE_GROWTH_INTELLIGENCE_SPECIFICATION.md](SALES_PERFORMANCE_GROWTH_INTELLIGENCE_SPECIFICATION.md). It verified the actual Invoicing owner semantics, direct and converted invoice sources, signed Credit/Debit correction treatment, frozen financial snapshots, current Analysis persistence/worker boundaries, and the reusable typed-handler extension design. No backend or frontend source code was changed.

The proposed population is finalized receivable Invoice/CreditNote/DebitNote facts owned by Invoicing; Sales quotations/orders remain commercial intent and are not an analytical financial source. The specification defines period/currency rules, formulas, deterministic materiality recommendations, mandatory source completeness/watermarks, evidence/result contracts, definition-scoped security, bounded performance workloads, and 25 executable fixture scenarios.

Implementation remains blocked on four explicit approvals: the Invoicing bulk read capability and completeness/watermark contract, Finance Owner choice of `document_date` versus `posting_date`, Product Owner approval of `SalesMaterialityPolicyV1`, and channel completeness/security acceptance. This is a readiness document only; P4-D remains historical integrated acceptance against backend `d7671d8fc08aa7b54a046d9ca143e7e28c0756d0`, and the overall package remains `NOT COMPLETE`.

## Backend truth/reliability closure — 2026-12-02

The backend-only closure is verified in [backend-truth-closure.md](evidence/collections-acceptance/backend-truth-closure.md). On a fresh canonical disposable database, the API and AnalysisWorker completed the same run with persisted `Completed` status, 39 evidence rows, 35 recommendation rows, six definition-v3 metrics, and successful HTTP reads for all published resources. The closure also covers own-run authorization, fail-closed recommendation evidence, source completeness, hard evidence bounds, durable queued cancellation, worker shutdown draining, and real database/schema readiness.

The final backend integrity gate additionally closes the recommendation-evidence selection regression: independent top-100 selection per approved rule now reserves every selected recommendation identity before filling the remaining sample budget. The deterministic skew fixture covered 603 high-value overdue items, three overlapping rule matches and nine smaller partial-settlement candidates; it produced 100 overdue and 12 partial recommendations, 109 distinct mandatory identities, 500 bounded evidence rows, deterministic ordering and zero unresolved recommendation evidence references. Focused Analysis tests passed 14/14, PostgreSQL publication tests 7/7, and ArchitectureTests 23/23 after the correction.

The remaining “no recommendations / queued history” observation is handed to the frontend as stale/error/empty-state handling; it is not supported by the persisted or HTTP backend truth. Finance/domain approval, historical/branch source contracts, cash KPIs, and production-capacity certification remain open or deferred as already recorded.

## Frontend decision-workspace closure — 2026-12-02

The Collections Analysis Decision Workspace (`frontend/modules/subledger/pages/collections-analysis-page.tsx`) and supporting hooks/features have been redesigned, hardened, and verified against accepted backend baseline `94d4e9ab22caf76257b8abf81e4b9b807a88d5d4` and fresh canonical disposable PostgreSQL database (`todir_ea_p3_final_20261202`, 311 ordered scripts from 29 manifests, Development Seed `2026-10-10`) running the real API, AnalysisWorker, and Vite:

- **Canonical evidence & fail-closed integrity**: Fixed evidence identity to canonical pipe-separated `sourceType|sourceItemId` with bounded remote evidence resolution (`useLinkedRecommendationEvidence`), fail-closed `effectiveAccess` permission evaluation (`?? false`), `tenantId` + `legalEntityId` + permission-fingerprint query scoping, `useInfiniteQuery` pagination, `AbortSignal` cancellation, and idempotency-key preservation across uncertain retries.
- **Financial & prose integrity**: Grouped multi-currency metrics by `currency` without omission or cross-currency aggregation (`groupMetricsByCurrency`), reconciled all 6 metrics against real HTTP responses (`622,815.00 EGP` gross open/due/overdue debit, `30,550.00 EGP` open credit, `592,265.00 EGP` signed net open/due position; `39` evidence rows; `35` recommendations across `31` customers). Removed misleading positive coloring/shield from signed net positions, formatted recommendation amounts via `MoneyDisplay` (no raw `.000000` strings), and replaced fixed-height grids with auto-height governed `Table` components.
- **12-state & real-stack acceptance**: Real-stack Playwright `5/5` passed covering no auto-run, explicit run completion, all 6 metrics, exact linked evidence, Accept/Defer/Reject persistence across reload, real `409` conflict recovery, genuine empty real-backend run on `SECONDARY` (`d8eb39bb-b048-7c5d-bacd-e3a923eee21c`), actual restricted user `403` (`sales@atlas.com`), simulated `500` error handling, multi-currency + page-2 evidence + cancelled state, English LTR, and 390px mobile RTL. All fresh screenshots were inspected.
- **Permanent skill reinforcement**: Updated `.agents/skills/erp-frontend-architect/references/erp-domain-safety.md` Section 5.
- **Remaining**: Finance/domain owner approval, Product Owner acceptance, full Analysis module completion, and production-capacity certification remain open.

## EA-P4-D-FE integrated frontend acceptance — 2026-12-02

The frozen accepted frontend (`7b0f2a671939aacddab50e0cf0825e20665322c3`) was verified against the latest integrated backend baseline `d7671d8fc08aa7b54a046d9ca143e7e28c0756d0` on fresh canonical disposable PostgreSQL `todir_ea_p4d_fe_20261202` (316 ordered scripts from 29 manifests, Development Seed `2026-10-10`) with zero frontend code changes required:

- **Real-stack financial & Playwright verification**: `REAL-1` (`15.1s`) and `REAL-2` + `SIMULATED-3..5` (`4/4 in 56.9s`) passed in `analysis-p4c-acceptance.spec.ts`, confirming all 6 metrics (`622,815.00 EGP`, `30,550.00 EGP`, `592,265.00 EGP`), `39` evidence rows, `35` recommendations across `31` customers, reopen without POST, `409` note retention, 390px mobile RTL review, `SECONDARY` empty fixture, and `sales@atlas.com` `403`.
- **Real paused-submission & cursor HTTP verification**: Against `Api.dll` (`d7671d8f`) with `TODIR_ANALYSIS_SUBMISSIONS_ENABLED=false`, saved results remained accessible (`200`, `39` evidence, `35` recommendations), new submissions returned `503 analysis.processing_paused`, and malformed cursors on both `/runs` and `/evidence` returned `400 analysis.cursor_invalid`.
- **Frontend gates**: `architecture:frontend`, `localization:verify`, `api:drift` (64 paths), `test:frontend`, and production Vite build (`collections-analysis-page-BiGG8s_V.js`, `68.70 kB | gzip: 14.06 kB`) all passed. Root `tsc` and all `frontend/modules/subledger/**` files had 0 TypeScript errors; `pnpm run typecheck` reported 1 pre-existing external error in `modules/support/pages/support-admin-page.tsx(426,61)` (outside Analysis ownership).
- **Remaining**: Finance Owner approval, Product Owner acceptance, production-capacity certification, and `MODULE COMPLETE` remain open.

## P4-C frontend experience, resilience & integration gate — 2026-12-02

The P4-C frontend integration and resilience acceptance is `COMPLETE` for its authorized frontend scope against accepted backend baseline `a15646a59145cebbbeac6c8686877ff787cb371f` and fresh canonical disposable PostgreSQL `todir_ea_p4c_final_20261202` (314 ordered scripts from 29 manifests, Development Seed `2026-10-10`), recorded in [p4-c-frontend-acceptance.md](evidence/collections-acceptance/p4-c-frontend-acceptance.md):

- **P4 backend contract & resilience integration**: Added `failureCode` support to `AnalysisRun`, distinct problem-code classification (`analysis.processing_paused`, `analysis.admission_capacity`, `analysis.idempotency_conflict`, `analysis.cursor_invalid`, `analysis.dataset_limit_reached`, `analysis.module_unavailable`), scoped `sessionStorage` pending-submission recovery (`actorId|membershipId|tenantId|legalEntityId|dueBefore`) preserving the exact `idempotencyKey` across reloads and paused-service recovery, cooperative cancellation pending/race-completion handling, and `cursor_invalid` list recovery.
- **Evidence, history & 409 integrity**: Legacy evidence fallback without `evidenceReferences` now fails closed unless the complete bounded population has been examined unambiguously; history and evidence lists deduplicate by stable ID across pages; `CollectionsRecommendationReviewDialog` retains user-entered notes in read-only mode on `409` conflict.
- **Real-stack & simulated verification**: `pnpm run typecheck`, `pnpm run architecture:frontend`, `pnpm run localization:verify`, `pnpm run api:drift`, `pnpm run test:frontend`, production Vite build, and Playwright `analysis-p4c-acceptance.spec.ts` (`5/5` covering `REAL-1`, `REAL-2`, `SIMULATED-3`, `SIMULATED-4`, `SIMULATED-5`) all passed after the final change. Shared `AppShell` layout issues (1280x720 header clipping, tenant/user identity wrapping, language-switch wrapping, mobile header height) are logged separately outside Analysis ownership.
- **Remaining**: Finance Owner approval, Product Owner acceptance, full P4 backend production-capacity certification, and `MODULE COMPLETE` remain open.

## Stable statuses

`USER_LOCKED`, `ENGINEERING_RECOMMENDED`, `APPROVED`, `NEEDS_OWNER_APPROVAL`, `BLOCKED`, `DEFERRED`, and `SUPERSEDED` are used throughout this package. “Recommended” is not “approved”.

## P4-A performance and operational protection checkpoint — 2026-12-02

P4-A backend acceptance is `COMPLETE` for its authorized local integrity/performance gate, while this is not full P4 completion or production-capacity certification. The recovered PostgreSQL environment completed fresh 50k, exactly-100k-total, and beyond-boundary runtime evidence using one disposable clone per scenario. The 100k-total runs completed; the 100,040-source-fact runs failed closed with `analysis.dataset_limit_reached` and no partial publication. The implemented correction is recorded in [analysis-performance-operational-evidence.md](evidence/collections-acceptance/analysis-performance-operational-evidence.md): tenant-fair job admission with a short claim-decision advisory lock, a running-tenant lease index, a due-date pagination index, and bounded benchmark preparation/telemetry. No frontend code, public API, financial formula, recommendation rule, evidence bound, or historical result was changed.

## P4-B-R security, recovery and operational gate — 2026-12-02

The focused backend correction and fresh evidence are recorded in [p4-b-security-reliability-evidence.md](evidence/collections-acceptance/p4-b-security-reliability-evidence.md). Actor-safe idempotency and malformed-cursor handling are now covered by the 18/18 Analysis suite. RabbitMQ-connected startup and interruption/recovery passed, the encrypted logical backup and isolated restore passed, the restored database retained 51,002 history rows across two tenant/legal-entity scopes, and the restored API returned readiness `200`. The clean Development Seed oracle after the last source change remains **622,815 EGP** gross debit, **30,550 EGP** open credit, **592,265 EGP** signed net, **39** evidence rows and **35** recommendations.

Delivery remains `NOT COMPLETE`, not a production sign-off: the large-history proof is a bounded persisted-history/cursor/recovery proof and does not populate 51,002 financial result graphs; a full production role/membership recovery matrix, infrastructure rollback exercise, contractual RPO/RTO and finance-owner approval remain open. Redis invalidation was unavailable on the local operational Worker host but PostgreSQL remained authoritative. No frontend code or frontend test was modified; P4-C/P5 were not started.

## P4-B-F final backend engineering closure — 2026-12-02

Backend engineering closure is `COMPLETE` for the authorized local release-candidate gate. Exact idempotent recovery is resolved before submission pause/capacity; active identity and membership are re-read for authorization; API admission no longer mistakes the API process worker flag for an external AnalysisWorker; worker readiness reflects a started enabled loop and recent heartbeat; and history/evidence cursors are bound to scope. A forward-only `hr-forward-fix-cache-scope-security-z.sql` keeps the strict Redis revision function authoritative after later HR cache scripts.

Post-change real PostgreSQL proof used fresh `todir_p4bf_final_20261202` (316 ordered scripts, Development Seed) and cutoff `2026-12-02`: run `01a23853-bbf3-72bf-a6da-e0508e8b8bf7` persisted `Completed/Completed`, gross open/due/overdue debit `622,815 EGP`, open credit `30,550 EGP`, signed net open/due `592,265 EGP`, `39` evidence rows, `35` recommendations and zero unresolved evidence references. HTTP reads for all published resources returned `200`; disabled worker readiness returned `503`, enabled readiness `200`; cross-tenant result access returned `403`; malformed cursor returned `400`; repeated cursor retrieval was stable; Redis acceptance passed `12/12`.

The matched mixed-load rerun retained historical Scenario C P99 observations `496.76 ms`, `774.95 ms` and `3304.93 ms`, and recorded fresh Scenario C `p50 189.16`, `p95 250.35`, `p99 269.17 ms`, `40.63 RPS`, zero errors, 20,427 source facts, 500 evidence rows and zero unresolved references. Local budgets are p95 ≤500 ms, p99 ≤1000 ms, zero HTTP errors and zero sampled lock waits; this is local engineering evidence, not production capacity certification.

Production RPO/RTO, external identity-provider recovery, infrastructure rollback/canary capacity, Finance Owner approval and Product Owner acceptance remain separate gates. Frontend source remains untouched; P5 and new analytical capabilities were not started.

## Completed P1 work

- Current-state reconciliation and ownership map.
- Ranked pilot comparison with an explicit conditional fallback.
- Recommended module boundary and worker/process design.
- Typed read-contract, temporal/financial truth, immutable-result, recommendation/review, security, UX, API and performance contracts.
- Per-analysis pilot specification using the repository template.
- P2 execution blueprint, acceptance matrix, owner brief, handoff and documentation verification.

## Remaining gates

The Product Owner authorization approved Collections Hygiene, the formal Analysis boundary, the separate Analysis worker process, reuse of existing entitlement/lifecycle controls, the authorized review role projection, and advisory-only recommendations. No P1 or future Analysis slice was started. The P2 foundation and P3 engineering gates pass on disposable evidence; P3 is `READY_FOR_FINANCE_OWNER_APPROVAL` until the financial/domain owner accepts the signed arithmetic, current-source limitation, and cash-metric deferral. Two pre-existing Subledger performance-fixture assertions remain red in the broader Subledger suite; they are classified as external to Analysis and were not modified. Development Seed/local measurements are not production-capacity certification.

## P3 verification checkpoint

- Authorized scope: close the Collections Pilot business and verification gaps only; no P1 restart, no Decision Recommendation module, no Quality reopening, and no P4.
- Completed: current source extraction without due-date truncation, definition v3 gross/signed financial formulas, bounded RepeatableRead snapshot across pages, visible party identity capability, stable evidence identity, persisted evidence/recommendation provenance, explicit unsupported-cash/current-source warnings, failed-run handling, recommendation rejection UI, i18n parity, fresh canonical migration/seed, Analysis/Directory/Subledger/security tests, diagnostic smoke, and two successful 100-sample controlled-load repetitions.
- Closure correction: protected result/evidence/recommendation endpoints require their own permissions; frontend run/review actions are permission-gated, selected run state is cleared on legal-entity changes, query keys and requests retain legal-entity scope, technical watermarks are hidden from business presentation, and completed evidence/recommendation explanations are localized for English as well as Arabic.
- Fresh environment: disposable PostgreSQL 18.6 database `todir_p3_final_corrections_20261129`; `289` ordered scripts from `28` manifests; Development Seed Ready `2026-10-10`; no `-PreMigrationSql`.
- Performance: diagnostic `210/210` successful requests with p95/p99 correctly insufficient; controlled repetitions each completed `6,600/6,600` requests with zero errors and zero maximum lock waits at concurrency `1,4,8`. Full p50/p95/p99 ranges and resources are in the final correction evidence.
- Remaining: finance/domain owner approval, production-scale/capacity certification, historical and branch-capable source contracts, and approved payment/bank read capabilities for cash KPIs.

## P2 execution checkpoint

- Authorized scope: P1 approval closure plus the Analysis foundation and Collections Hygiene vertical slice only.
- Completed: P1 decision documents reconciled; Analysis module/schema/worker/API, Subledger read capability, seed entitlements, owning-module frontend route with history/evidence pagination, PostgreSQL reliability tests (8/8), security tests (7/7), canonical disposable migration/seed, HTTP smoke, RabbitMQ-connected smoke, real-browser acceptance (2/2), corrected A–E mixed-load evidence with two reordered 240-request repetitions, and documentation/checksum review.
- Deferred by explicit scope: production-capacity certification and customer-scale datasets. P3/P4 were not started.
- External classification: the full Subledger integration suite is 39/41; two large-scale fixture assumptions fail before Analysis-specific assertions. No Analysis or Subledger production logic was changed to force success.
- Final evidence: `evidence/collections-acceptance/collections-pilot-evidence.md`, `worker-reliability.md`, `mixed-load.md`, browser screenshots, benchmark run records, and historical P0/P1 evidence.

## Consolidated P2 gap audit

| Requirement | Existing implementation / evidence | Gap or severity | Owner / correction | Acceptance condition |
|---|---|---|---|---|
| Auth, entitlement and lifecycle | API permission checks, module lifecycle guard, seed permissions, API and security smoke | PASS for tested admin/tenant/entity paths; broader role matrix remains limited | Analysis API/security | Unauthorized, inactive, wrong-entity and wrong-tenant requests fail closed |
| Request validation and idempotency | Server validation, request hash, concurrent PostgreSQL test, HTTP `202/409/400`, `X-Idempotency-Key` compatibility | PASS for authorized P2 cases; broader cursor/role matrix remains limited | Analysis API/source contract | Invalid entity/filter/party inputs are rejected before a job; concurrent duplicates produce one run |
| Durable job claiming | `SKIP LOCKED`, lease token, renewal, retry budget, cancellation, fenced publication | PASS for PostgreSQL stale-lease and retry-budget tests; process termination/recovery is not a chaos certification | Analysis Worker/repository/schema | Duplicate claims, stale leases, retry/permanent failures, shutdown recovery and cancellation are proven |
| Source completeness and financial truth | Bounded Subledger capability and deterministic seeded EGP result | PASS for seeded source watermark/metrics; synthetic dataset does not cover every currency/reversal fixture | Analysis/Subledger contract tests | Metrics reconcile to exact seeded source truth and unsupported history/branch is explicit |
| Immutable publication and reviews | Immutable result/evidence/review triggers, legal-entity review scope, optimistic version, HTTP review `204` | PASS for tested completed recommendation; full role matrix remains limited | Analysis repository/API | Cross-tenant/recommendation-scope review is denied; stale version is rejected |
| Frontend journey | Route, filters, explicit run, result/history/evidence/recommendation UI, real Playwright evidence | PASS 2/2 on real Vite/API/PostgreSQL/Worker stack; mobile/LTR and no-auto-run checks included | Subledger Analysis page + Playwright | Authorized journey, responsive RTL/LTR, denial, no-auto-run and review are captured and inspected |
| Operational mixed load | Corrected A–E harness, 240 requests/scenario, concurrency 8, 20,000 synthetic open items, two reordered repetitions, mixed reads plus safe application preview, overlap and resource proof | P99 is measured at 240 samples but local variance remains; local-only and not production certification | Performance harness/Worker evidence | Errors, latency, throughput, PostgreSQL and Worker contention/recovery are measured and labelled |
| Repository gates | Builds, focused tests and runtime acceptance recorded | Two pre-existing Subledger performance-fixture assertions remain outside Analysis ownership; Medium | Preserve and document unless regression is proven | P2 Analysis gates pass; unrelated failures remain separately classified |
| Documentation continuity | P2 evidence, worker reliability, mixed-load record, manifest and checksums | No open P2 documentation gap | Enterprise-analysis docs | Current evidence, limitations and checksums match the delivered scope |

## P5-SALES-02 source contract and specification hardening — 2026-12-03

Status: `DESIGN_HARDENED_NOT_READY_FOR_IMPLEMENTATION`. The independent audit is recorded in [sales-source-contract-hardening.md](evidence/collections-acceptance/sales-source-contract-hardening.md) and the specification addendum in [SALES_PERFORMANCE_GROWTH_INTELLIGENCE_SPECIFICATION.md](SALES_PERFORMANCE_GROWTH_INTELLIGENCE_SPECIFICATION.md).

The audit makes the Invoicing-owned source boundary exact: finalized receivable invoices are the population; direct invoices are valid; anonymous POS cash is explicitly excluded; named POS, Sales, Projects, and Service channels require finalized Invoicing proof. It separates header/line facts, net from gross/charge/tax/rounding, and correction-document net from persisted relationship gross. Multi-level correction lineage, invalid/ambiguous links, unsupported snapshots, source completeness, entity-wide/selected/branchless scope, separate currencies, and currency-aware materiality are specified with fail-closed states.

The proposed internal `IInvoicingSalesAnalysisReadCapability` requires trusted tenant/entity/branch scope, read-only `RepeatableRead`, stable watermark/snapshot, keyset cursor, expiry, cancellation, explicit document/line bounds, page maximum 500, and set-based reads. The existing Collections 100,000 bound is analyzer-local. Recommendation selection reserves canonical mandatory evidence before sampling and retains the hard 500-row publication bound.

No production code, migration, invoice snapshot v2 change, frontend code, runtime/build/performance test, or P4 implementation was performed. Owner decisions remain required from Invoicing, Finance, Product, Security, and Service; the current Service work-order source identity rejects a subsequent different charge by idempotency conflict rather than adding a second line, and therefore blocks complete Service attribution until resolved.

## P5-SALES-02R design consistency and contract closure — 2026-12-03

Status: `COMPLETE_FOR_DESIGN_CONSISTENCY`; Sales implementation remains `DESIGN_HARDENED_NOT_READY_FOR_IMPLEMENTATION`.

The closure corrected the remaining documentation discrepancies: F.1 now uses only compatible net values (`invoiced_net_before_corrections - eligible_credit_net + eligible_debit_net = net_invoiced_sales`); header/line, tax, discount, charge, rounding, frozen financial context, FX, correction-document net, and relationship gross are explicitly separated. Top-five concentration is now descriptive until an approved minimum population/policy exists; HHI and a combined gate are evaluated without inventing thresholds. Null source metadata is `UnknownLegacyOrigin` unless creation provenance proves `ConfirmedDirect`.

The Invoicing contract now defines complete document and line facts, independent keyset pages, typed cursors, session metadata, RepeatableRead/RLS/expiry/cancellation semantics, snapshot versus watermark distinction, and coverage/completeness rules. Actual Service code was rechecked: a second charge under the current WorkOrder source tuple receives `invoicing.source_idempotency_conflict` when key/hash differ; it is not silently reused. Per-charge identity is recommended but remains an owner decision.

F01–F25 remain preserved and F26–F50 design fixtures cover the newly closed discrepancies. No production code, migration, public API, frontend, runtime, build, PostgreSQL, or performance work was performed.

## P5-SALES-02R1 final Sales source-contract edge closure — 2026-12-03

Status: `COMPLETE_FOR_FINAL_CONTRACT_CLOSURE`; Sales implementation remains `DESIGN_HARDENED_NOT_READY_FOR_IMPLEMENTATION`.

| Gate | Result | Evidence / limitation |
|---|---|---|
| Independent source coverage | PASS (CONTRACT CLOSURE) | Document pages, line pages and session aggregate require per-channel included/excluded/unsupported/unavailable/unverified status, counts, lines, currency amounts, exclusions, warnings, boundary proof and watermark state. An in-scope unproven channel cannot be `Complete`. |
| Correction document/line lineage | PASS (FAIL-CLOSED DESIGN) | Stable tenant/entity correction/original document identities, optional line identities, multi-level traversal and missing/ambiguous/cyclic states are explicit. Current `invoice_relationship` is document-level, so unproven line attribution remains suppressed/`NotReady`. |
| Trusted authorization context | PASS (CONTRACT CLOSURE) | The capability is bound to existing `SessionContext`, `AuthorizationSubject`, `IAuthorizationSubjectStore` and `IPermissionAuthorizer` boundaries; query scope cannot widen trusted entity/branch scope and a cursor is not an authorization grant. |
| Direct versus unknown origin | PASS (CONTRACT CLOSURE) | F02 requires trusted creation provenance for `ConfirmedDirect`; F41 remains `UnknownLegacyOrigin`, stays in totals and warns/suppresses channel attribution. |
| Customer display/privacy | PASS (CONTRACT CLOSURE) | Minimal immutable display projection from Invoicing frozen party evidence is specified; raw PII/live relabeling are excluded and missing display evidence never drops financial totals. |
| Owner approvals | OPEN | Invoicing bulk/source coverage/lineage/session watermark; Finance date/signs/net-gross/rounding; Product materiality/minimum population/Top-5/HHI wording; Security trusted auth/scope/visibility/PII; Service charge-to-invoice identity and multi-charge workflow. |
| Runtime/build/PostgreSQL/performance | NOT RUN — OUT OF SCOPE | Documentation/source audit only; no production C#, frontend, migration, snapshot-v2, API, worker or runtime claim. |

The exact source audit, current code boundaries, fail-closed rules and unresolved owner decisions are recorded in [P5-SALES-02R1 evidence](evidence/collections-acceptance/sales-source-contract-hardening.md). This is not implementation readiness, runtime acceptance or `MODULE COMPLETE`.

### Final acceptance concern classification

| Concern | Classification | Result |
|---|---|---|
| Source Coverage Semantics | `BLOCKER` — corrected | Added the exact finalized-receivable document/line/currency denominator and explicit document/line/amount reconciliation results. Incomplete selected channels remain fail-closed. |
| Branchless Authorization | `BLOCKER` — corrected | Aligned the bulk contract with existing Invoicing authorization: branchless documents require legal-entity/tenant scope; branch-only access cannot expand to branchless records. |
| Historical Customer Identity vs Current Display Authorization | `NON-BLOCKING` — verified | Immutable PartyId/historical label is separate from current trusted result/entity authorization. Denied display hides identity only; financial facts remain intact. |

## P5-SALES-03R — Multi-channel Sales Intelligence backend truth and acceptance closure — 2026-12-03

| Gate | Result | Evidence / limitation |
|---|---|---|
| Shared Analysis definition/handler dispatch | PASS IN CODE | `sales-intelligence` v1 is registered beside Collections Hygiene v3; legacy requests remain Collections v3. |
| Owner source boundaries | PASS IN CODE | Invoicing and POS expose normalized read capabilities; Analysis has no direct source-table SQL. |
| Commercial source truth | PASS IN CODE | Finalized receivables, completed POS checkout/accounting facts and completed returns only; failed/recovery/draft/refund/payment-only rows are excluded. |
| No-double-count | PASS UNIT ORACLE | Named POS invoice is excluded from the invoice stream; the deterministic oracle reconciles to 2,200 EGP. |
| Evidence reservation | PASS UNIT ORACLE | 700 high-value facts plus a smaller selected return produce 500 evidence rows with mandatory evidence retained and deterministic rerun. |
| Build and focused tests | PASS | Analysis 21/21 (9 unit + 12 PostgreSQL), Invoicing 18/18, POS 32/32, Subledger compatibility 1/1; Release solution build 0 warnings/0 errors. |
| Architecture gate | PASS | 23/23 after moving the Invoicing owner source to `Repositories/`. |
| Real PostgreSQL publication and clean seed regression | PASS | Disposable `todir_sales03r_20261203`; Sales run `01a23ce7-3b80-78b7-9676-5df5b9bc99ac` = 2,200 EGP, 6 evidence, 2 recommendations, zero unresolved; Collections run `01a23ce7-9a6a-78b1-81f1-7aaf56e9465b` = 622,815 / 30,550 / 592,265 EGP, 39/35, zero unresolved. |

P5-SALES-03R backend technical acceptance is **PASS for the executable scope**. The starting SHA was `647dea91d6c1e12377d1dc0bd0e9fc1bf8f03c1e`; the final pushed SHA is recorded after delivery. Remaining owner decisions are Finance date/correction semantics, Product materiality/recommendation policy, Security source-scope permission freeze, and Service multi-charge lineage. No frontend code changed; this does not authorize frontend implementation, declare `MODULE COMPLETE`, or start P4. See `evidence/collections-acceptance/sales-intelligence-backend-delivery.md`.

## P5-SALES-04 — Backend truth, runtime and readiness closure (superseded by P5-SALES-05) — 2026-12-03

P5-SALES-04 was **READY FOR OWNER APPROVAL AND FRONTEND HANDOFF** for its additive contract; P5-SALES-05 supersedes it with definition version 3 and the current `NOT COMPLETE` decision. The hard 500-row evidence limit and mandatory deterministic evidence reservation remain intact.

Fresh real-stack evidence:

- Sales run `01a23d15-4e69-7667-8b20-ec74c441d37f`: **2,200 EGP**, six evidence rows, recommendations suppressed because the current owner contracts do not prove a durable population boundary/watermark; no duplicate POS invoice or refund revenue was added.
- Collections v3 run `01a23d1b-2b81-70ca-a6d0-7b055f2eeb7f` on `todir_sales04_collections_20261203`: gross debit **622,815 EGP**, open credit **30,550 EGP**, signed net **592,265 EGP**, exactly **39 evidence**, **35 recommendations**, and **0 unresolved evidence references** by direct SQL.
- Canonical migrator completed 315 ordered scripts from 29 manifests and Development Seed Ready `2026-10-10`; no volume deletion, RLS weakening or business-data reset was used. No frontend source changed.

Final owner decisions remain: durable source marker/population denominator, Finance date/correction semantics, currency-aware materiality and recommendation policy, definition-scoped source permissions, atomic cross-source snapshot policy, and Service multi-charge identity. These limitations block a `Complete` source claim and recommendation enablement, but do not block safe partial publication or frontend contract consumption after owner approval. This is not `MODULE COMPLETE`, P4 work or frontend acceptance.

## P5-SALES-05 final execution status — 2026-12-04

Status: **NOT COMPLETE**. The backend correction and executable acceptance evidence are complete for the authorized technical scope, but owner decisions and an unrelated unchanged Subledger baseline failure prevent an unqualified repository/module completion claim.

- Canonical Sales runtime `01a23e3d-29dc-7047-ae4b-ab2795454247`: **2,200 EGP**, 6 evidence, 0 unresolved references.
- Canonical Collections v3 runtime `01a23e3d-6d8c-7a17-b718-668b3935842b`: gross debit **622,815 EGP**, open credit **30,550 EGP**, signed net **592,265 EGP**, 39 evidence, 35 recommendations, 0 unresolved references.
- Dedicated Sales matrix: real PostgreSQL/API/AnalysisWorker at 1k/10k/20k/50k/100k; all completed, every run 500 evidence and 0 unresolved references; resource, phase and query-plan artifacts retained.
- Real cancellation/concurrency control: worker concurrency 2, first run completed, second cancelled, HTTP `202`.
- Focused final tests: `CommercialSalesAnalyzerTests` 11/11 and `AnalysisPostgresIntegrationTests` 13/13; Release solution build 0 warnings/0 errors.
- Complete F01–F50 execution record: [sales-f01-f50-execution.md](evidence/collections-acceptance/sales-f01-f50-execution.md). Owner-dependent cases remain explicit `DEFERRED_OWNER`/`DEFERRED_RUNTIME`.

The latest implementation separates population boundary, snapshot provenance, bounded fingerprint and durable watermark; isolates per-currency/rule policy; enforces High > Medium > Low priority; and preserves mandatory evidence reservation plus the hard 500-row publication fence. No frontend code changed, no P4 work started, and `MODULE COMPLETE` is not authorized.

Final gate rerun on 2026-12-04: `SalesIdentityAuthorizationAcceptanceTests` **1/1 PASS** on a disposable cloned database; `ApiCompositionTests` **5/5 PASS** with the required seeded-runtime password; Release build and format verification pass; manifest JSON and **107** documentation checksums verify. The stale `erp_app` password causing the earlier authentication 500 was restored on the disposable development cluster. The remaining `NOT COMPLETE` status is unchanged because owner decisions and the unchanged Subledger latency baseline remain open.

## P5-SALES — integrated product acceptance and release closure — 2026-12-04

Status: **NOT COMPLETE**. The integrated Sales Intelligence client/backend contract is implemented and statically verified, but production exposure remains prohibited because the final real-stack frontend journey and the current definition-scoped history/security paths could not be rerun after the latest changes while Docker/PostgreSQL was unhealthy.

- Frontend contract corrections: scoped `analysis.sales-intelligence.*` permissions, `code=sales-intelligence` history requests, `DocumentDate`-only new-run input, exact `Accepted`/`Rejected`/`Deferred` review decisions, canonical `evidenceReferences`, nullable-safe v3 DTOs, privacy-safe historical labels, localized source identifiers and business error mapping.
- Fresh local gates after the last frontend/backend change: `pnpm run typecheck` PASS; `pnpm run test:frontend` **319/319 PASS**; `architecture:frontend` and localization fixture verification PASS; `api:drift` validated **64 API paths**; frontend Vite Release build PASS; Backend Release solution build **0 warnings/0 errors**; `CommercialSalesAnalyzerTests` **15/15 PASS**; Collections Analyzer **7/7 PASS**; ArchitectureTests **23/23 PASS**.
- Existing accepted runtime oracles remain unchanged: Sales **2,200 EGP**, six evidence rows, zero unresolved references; Collections v3 gross debit **622,815 EGP**, open credit **30,550 EGP**, signed net **592,265 EGP**, exactly 39 evidence and 35 recommendations, zero unresolved references.
- Docker recovery evidence: `com.docker.service` is `Stopped`; Docker Engine `/version` and `/containers/json` return HTTP 500; `127.0.0.1:15432` is owned by `com.docker.backend` but no PostgreSQL credentials/session were proven. No volume deletion, reset, RLS weakening or credential bypass was attempted.
- The full Analysis test project reports **22 PASS** and **14 environment-gated failures** because `TODIR_ANALYSIS_TEST_CONNECTION`/admin connection are unavailable; these are not converted into PASS. Real-stack frontend Playwright, current PostgreSQL history revocation/cursor probes and fresh integrated publication after this change remain open.

Supported backend development contract and frontend development surface are available for isolated development. Remaining release blockers are the unavailable real-stack environment, external Subledger 2/2 latency regressions, unaccepted calibrated 100k local repetition, and owner decisions recorded in the decision register. This does not authorize production exposure, P4, or `MODULE COMPLETE`.

## P5-SALES runtime recovery and final acceptance — 2026-12-04

Status: **NOT COMPLETE**. This recovery pass closed the executable static defects and preserved the supported contract, but Docker/WSL could not be restored to a usable PostgreSQL engine and the required fresh real-stack acceptance therefore remains open.

- `analysis.sales_population_limit` now maps to the existing localized Sales dataset-limit message; the new regression assertion passes.
- Sales creation rejects `PostingDate` at both API validation and analyzer execution with `analysis.sales_date_basis_invalid`; historical result reads remain unaffected. The module manifest now declares all `analysis.sales-intelligence.*` permissions.
- Fresh checks: CommercialSalesAnalyzer **16/16**, F04/F11 **2/2**, Invoicing **18/18**, POS **32/32**, Architecture **23/23**, frontend **319/319**, typecheck/architecture/localization/API drift, OpenAPI (**Sales 23 paths**), Release build (**0 warnings/0 errors**), Vite build and format all pass.
- Full Analysis after the final source change reports **23 PASS / 14 environment-gated failures**. F49 is one of the blocked PostgreSQL tests; it was invoked explicitly and stopped at the required missing connection guard, not waived.
- Docker recovery remained blocked by `com.docker.service` stopped, SCM `Access is denied`, WSL shutdown/relaunch not restoring the engine, and repeated `192.168.65.7:2376 no route to host` logs. The native PostgreSQL services were not substituted without approved disposable admin/runtime credentials.
- The F01–F50 authoritative table contains **33 PASS/PASS FOR SOURCE CONTRACT rows and 17 `DEFERRED_OWNER` rows**. Existing accepted Sales/Collections financial oracles remain 2,200 EGP and 622,815/30,550/592,265 EGP with 39/35 and zero unresolved references, but were not recaptured after this source change.

Full evidence is in [sales-runtime-recovery-acceptance.md](evidence/collections-acceptance/sales-runtime-recovery-acceptance.md). The precise external environment action is Docker Desktop Service/WSL/Hyper-V engine-route repair or a governed isolated CI acceptance job. No volume, business data, credential, RLS policy or frontend feature was changed.

## P5-SALES local recovery superseding result — 2026-12-04

The local environment is recovered for bounded acceptance. The existing `todir-postgres-1` container was restarted from its existing persistent volume, completed WAL recovery, became healthy, and accepted both the approved runtime connection on `127.0.0.1:15432` and the container-local admin connection. No shared volume, business data, role, credential or RLS policy was reset or removed.

- Fresh template0 migration/seed database `todir_sales_local_20261204062547`: canonical DbMigrator **315/315 scripts**, Development Seed Ready `2026-10-10`, separate admin/runtime credentials; F49 passed there and the disposable database was removed after the run.
- After the cursor assertion was made seed-safe, the rebuilt Analysis PostgreSQL suite passed **37/37** against migrated local PostgreSQL. The test no longer assumes December finalized invoices in the raw Development Seed; it validates uniqueness and foreign-cursor binding for any bounded population, while F49 independently proves repeatable-read finalization exclusion.
- Real local API + separate AnalysisWorker + PostgreSQL: Sales run `01a23f51-af21-7cb5-ae50-38cb2061a498` returned **2,200 EGP**, 6 evidence, 0 unresolved; Collections run `01a23f52-05ad-794b-96dc-80287f9ffd0e` returned **622,815 / 30,550 / 592,265 EGP**, 39 evidence, 35 recommendations, 0 unresolved. Sales permission revocation probes returned **403** for history/create/result/evidence/recommendation/own-run/cancel boundaries.
- Follow-up review-boundary probe `sales-runtime-20261204064523_afb89991` used one persisted evidence-linked disposable fixture because the exact Sales oracle emitted no recommendations. Revoking `analysis.sales-intelligence.recommendation.review` returned **403**, and the restored-permission review request completed before disposal; the fixture was not used for financial totals.
- Real frontend Playwright against local Vite/API/Worker/PostgreSQL: **3/3 PASS** for no implicit run, real publication/review persistence/409 handling, English desktop, Arabic desktop, 390px Arabic mobile, and secondary-entity empty isolation. Fresh screenshots were inspected.
- Performance: the local run reached worker publication phases at 1k/10k/20k mixed invoice/POS workloads, then stopped before a complete report because free disk fell to approximately 492MB. No new performance pass or production capacity claim is made; historical bounded artifacts remain labelled historical.

Final status remains **NOT COMPLETE**. Remaining blockers are the unchanged external Subledger latency baseline (2/2, actual 0 vs expected 3/1), owner decisions for durable source watermark/denominator, historical FX/materiality/concentration and Service multi-charge attribution, and the lack of a complete fresh high-cardinality performance report on this low-disk host. Production exposure, P4 and `MODULE COMPLETE` remain prohibited.

## P6 — Autonomous Engineering Mission authoritative checkpoint — 2026-12-05

This section supersedes prior recovery status statements for the resumed mission. Work resumed from `3773ee8e2bbd52f8d4b5af4456877345f4535860`; no production deployment was performed.

| Requirement | Current evidence | Result |
|---|---|---|
| Subledger exact-reference contract | Deterministic 50-row EGP/USD/EUR fallback fixture plus one exact `HOT-1` reference; allocation, remaining balance, priority, reason and versions asserted | **PASS — 42/42** |
| Sales source lineage | Recursive tenant/entity-scoped lineage validation; valid multi-level chain complete; cycle/branching fail closed | **PASS — focused 1/1; Analysis 45/45** |
| F01–F50 engineering coverage | 48 `PASS`/`PASS FOR SOURCE CONTRACT`; only F02 and F14 remain externally locked | **PASS with 2 precise external dependencies** |
| Real browser/API/worker/database | Separate populated and genuine empty/suppressed scenarios; Playwright 2/2; inspected Arabic/English/RTL/mobile evidence | **PASS** |
| Service/Invoicing | Same-charge idempotency and second-charge retryable conflict, one source invoice, no silent append | **PASS — 1/1** |
| Security and isolation | Security 7/7; architecture 23/23; permissions, tenant/entity/branch boundaries and lifecycle controls rechecked | **PASS** |
| Performance | Repeated 1k/10k/50k measurements, final 100k measurement, concurrency/cancellation, high-cardinality resources and query plans | **PASS — bounded local evidence, not production capacity** |
| Repository/release gates | Debug/Release build 0 warnings/errors; frontend 319/319; typecheck, localization, API drift 64 paths, migration policy 319 SQL files, release controls 73 | **PASS** |

The remaining blockers are specific external contract decisions, not missing engineering fixtures: F02 trusted provenance for legacy null-source direct invoices; F14 Finance-approved historical FX snapshot/rate-purpose semantics; Invoicing approval of a durable monotonic source-change marker/denominator and charge tax-treatment exposure; and Service approval of a stable multi-charge identity/workflow. The implementation remains fail-closed at each boundary. Delivery is therefore **BLOCKED** on those unavoidable external decisions; production exposure and `MODULE COMPLETE` remain prohibited.

## P7 — Permanent UX governance and Sales Analysis correction — 2026-12-05

The active mission continues from `3773ee8e2bbd52f8d4b5af4456877345f4535860`. Permanent governance is now recorded in the existing root/product/frontend/Analysis manuals and the canonical Analysis UX/API documents. Sales Analysis inherits trusted entity/branch context, renders only meaningful selectors, removes redundant company/date-basis/definition-version inputs, uses canonical market terminology, and preserves separate populated and empty/suppressed recommendation states. Final static gates after the last shell CSS correction pass: typecheck, architecture/localization, frontend **321/321**, API drift **64 paths**, Vite build, release controls **73**, and `git diff --check`. Fresh real-stack browser evidence remains blocked by unavailable Docker Engine; external financial/source/Service contracts remain unchanged.
