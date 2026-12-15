# Future-agent handoff

## Inventory Intelligence Product UX correction — 2026-12-15

The bounded persisted-projection presentation correction is ready for explicit Product Owner visual acceptance. Final evidence and inspected screenshots: [acceptance package](evidence/inventory-intelligence-projections-20261215/acceptance.md). Starting baseline `3e951650ce3557b5b46e63f87d83f50ecc41f6a6`; real-stack Playwright 2/2, frontend tests 9/9, TypeScript, architecture/localization, and Vite build passed. Analyzer tests 28/28 and API/Worker Release builds are retained from the unchanged accepted backend. The final run includes full-width availability/risk table checks and displays the authorized entity-wide value **37.25 EGP**. Human visual approval remains outstanding.

Do not reopen backend Analysis/Inventory engineering or the suspended Inventory Operational Excellence mission. Human visual approval remains outstanding. Production exposure and `MODULE COMPLETE` remain prohibited.

## Inventory Intelligence continuation — 2026-12-15

The bounded Inventory Intelligence correction assignment started at `d7987602c62b53b1feea932b88aa80c480ed2231`; tested source/evidence tree `acedf437a8a0ef0e501b54042522e3c76bb2999a`. Do not reopen the Inventory Operational Excellence mission. The current disposition is `READY FOR EXPLICIT PRODUCT OWNER REVIEW`; the final evidence is [here](evidence/inventory-intelligence-20261215/acceptance.md).

Verified locally on the tested tree: Analysis `73/73`, Inventory `47/47`, focused Inventory read measurement `1/1`, exact depleted-lot owner-source oracle `1/1`, Sales `2/2`, real-stack browser `2/2`, API/AnalysisWorker Release builds with zero warnings/errors, and a focused Ledger broker-recovery retest `1/1`. The lot oracle verified product activity 100 while the depleted lot had no balance and the other lot retained 50. The read measurement captured 7 source-read commands, one activity aggregate, one population count, and a two-movement query plan (0.340 ms execution on the seeded local database). The grouped Ledger suite had 59/60 pass while RabbitMQ was disabled; the exact worker-recovery case passed against a real local RabbitMQ broker on a separate migrated disposable database. Valued Sales returns were reconciled to 0.4 + 0.6 units, 1.6 + 2.4 EGP, two balanced posted journals, exact replay without duplicate stock/value, and changed replay rejection. Ten final screenshots and matching local runtime logs are under the evidence directory.

No known material blocker remains in this bounded assignment. Historical stock/FX, warehouse valuation allocation, supplier arrival prediction, unsupported turnover, unapproved slow-movement thresholds, live optional-source outage certification and production capacity remain deferred or unclaimed. Keep production exposure disabled. Explicit Product Owner review and operational approval remain separate; do not declare `MODULE COMPLETE`.

## Current Product/UX handoff — 2026-12-08

The current acceptance package is [product-ux-acceptance-20261208.md](evidence/collections-acceptance/product-ux-acceptance-20261208.md). Confirmed shell, history, date-language, Sales/Collections copy and mobile-context defects are corrected and visually inspected against fresh local evidence.

Fresh real-stack results: Sales **3/3** (populated `01a254f4-467c-7b7a-a3d5-f50288c599fb`, 2,200 EGP, 7 evidence, 3 current-policy recommendations, zero unresolved references); Collections **5/5** (`01a254cd-7e73-7760-ad06-2cdee0922060`, 622,815 / 30,550 / 592,265 EGP, 39 evidence, 35 recommendations, zero unresolved references). Frontend unit/slice **321/321**, architecture/localization, typecheck, API drift **64 paths**, release controls **73/73**, frontend build, backend Release build **0/0** and Architecture **23/23** passed.

The exact local screenshots and matching API/AnalysisWorker logs are in `artifacts/analysis-acceptance/product-ux-20261208/`. The next and only approval action is explicit Product Owner review; do not authorize production exposure or declare `MODULE COMPLETE`. The earlier host-admin authentication limitation is superseded by the recovered local admin connection and the complete Analysis **46/46** result, including 16 PostgreSQL cases.

## Final backend engineering handoff — 2026-12-08

The backend closure started at `6c98b9f24929029e9b1cc142ffb26bb8fb8dd0bd` and is described in [sales-final-engineering-closure-20261207.md](evidence/collections-acceptance/sales-final-engineering-closure-20261207.md).

Current evidence: Analysis `46/46`, FinanceBase `35/35`, Service `5/5`, Invoicing unit `20/20`, POS `32/32`, Invoicing API `16/16`, clean Subledger `42/42`, Security `7/7`, Architecture `23/23`, five passing 20-line p95 runs (`258.6/276.1/266.1/267.6/268.2ms`), and clean Release builds. The POS marker migration remains applied and verified with FORCE RLS, rollback, concurrency, tenant isolation and repeatable-read source probes.

The previous `354.7ms` p95 is superseded by the three fresh passing runs. Preserve the accepted Sales `2,200 EGP` and Collections `622,815 / 30,550 / 592,265 EGP`, `39/35` oracle. No frontend code changed; retained browser evidence is not a substitute for explicit human Product/UX acceptance. The backend is ready for that final approval; do not authorize production exposure, P4 or `MODULE COMPLETE`.

## Authoritative continuation handoff — 2026-12-07

Resume from `b316bf6359de228a7889fbeb95206c910175f968` using [sales-continuation-closure-20261207.md](evidence/collections-acceptance/sales-continuation-closure-20261207.md) as the current evidence boundary. Do not reopen the delegated product decisions or treat earlier owner-deferred statements as current blockers where the continuation implemented the approved direction.

Verified after the final source change: Analysis `46/46`, FinanceBase `35/35`, Service `2/2`, real browser `2/2`, Collections v3 exact oracle, and Release build `0/0`. The current Sales browser oracle is `2,200 EGP`, with `500 AnonymousPos`, `700 NamedPos`, and `1,000 UnknownLegacyOrigin`; persisted evidence references are resolved. All eight Sales permission revocation probes returned 403.

Remaining status is `NOT COMPLETE`: retain the two external Subledger defects, the local Invoicing p95 limitation, explicitly deferred/governed capability boundaries and the missing explicit human Product/UX acceptance. Do not authorize production exposure, P4 or `MODULE COMPLETE`.

## Local acceptance baseline freeze — 2026-12-04

Starting baseline: `ea464c289273ffe106ebae290a33c5bb37658a3f`. The supported non-production Sales baseline is frozen at **10,000 total-run facts**. Development configuration sets `TODIR_SALES_ANALYSIS_MAX_FACTS=10000`, while the environment override remains supported and bounded. The new default regression rejects 10,001 facts; the 100,000 historical artifacts are retained only as diagnostics and are not an accepted capacity claim.

The complete Analysis suite passed **39/39** on disposable `todir_sales_analysis_freeze_20261204` using separate runtime/admin connections after canonical **315-script** migration and Development Seed. F01–F50 is reconciled as **32 direct executable PASS**, **F06 source-contract-only**, and **17 DEFERRED_OWNER** (`F02,F05,F09,F14,F19,F20,F28,F31–F36,F40,F44,F45,F50`). The real route `/sales/analysis/intelligence` and backend wrong-entity probes preserve non-production Sales isolation.

Remain `NOT COMPLETE`: retain the two external Subledger defects, deferred historical FX/durable tracking, Service multi-charge governance and other mandatory owner dependencies. Do not claim production capacity or `MODULE COMPLETE`.

## Final local scope closure — 2026-12-04

Starting baseline: `58ec420264502b5b58cf8e351dbfa216a4305a68`. The local closure is verified but remains `NOT COMPLETE`.

The analyzer has a configurable aggregate fact limit across current/comparison periods and all sources. Focused tests passed **17/17** before the freeze extension and **18/18** after it; the default-limit regression rejects 10,001 facts. The earlier 1,000 / 5,000 / 10,000 generated-document measurements (1,056 / 5,252 / 10,497 facts) were collected under the former 100,000 setting and remain historical diagnostics only.

The real browser test passed **1/1** with no financial mocks and now covers explicit run, history, idempotency replay, cancellation, legal-entity history isolation and direct resource isolation, review persistence, Arabic RTL desktop/mobile, English desktop and no mobile overflow. Main scope-extension run `01a2410f-3a20-7ef4-b0d6-15c896f6ae64` completed with 2,200 EGP, 8 evidence, 2 recommendations and zero unresolved references; the canonical accepted 7-evidence/5-recommendation oracle remains preserved in the prior evidence record. The Collections v3 oracle remains 622,815 / 30,550 / 592,265 EGP, 39 evidence, 35 recommendations, zero unresolved.

Do not claim production capacity or `MODULE COMPLETE`. Retain the two external Subledger failures, historical FX and durable change tracking as deferred/externally governed items, and Service multi-charge attribution as a separately governed dependency. The disposable browser database `todir_sales_acceptance_browser_20261204` must be dropped after final verification; shared volumes and business databases remain preserved.

## P5-SALES local acceptance follow-up — 2026-12-04

The current local acceptance record supersedes earlier environment-blocked claims for the gates it explicitly covers. PostgreSQL cursor/F49 focused tests passed **2/2**, and the full Analysis PostgreSQL suite passed **37/37** on disposable migrated databases. The real Sales Release API + AnalysisWorker run `01a2407d-eee3-7b97-bd13-af50045bdfd7` published **2,200 EGP**, `AnonymousPos=500`, `NamedPos=700`, `UnknownLegacyOrigin=1,000`, **7 evidence**, **5 analyzer-generated recommendations**, **0 unresolved references**, and one persisted `Accepted` review.

The real browser suite `frontend/tests/e2e/sales-intelligence-real-stack.spec.ts` passed **1/1** against local Vite/API/PostgreSQL/AnalysisWorker without mocked auth or financial responses. It verified explicit execution, exact API reconciliation, evidence/recommendation linkage, review persistence, Arabic RTL desktop, Arabic 390px mobile without overflow and English LTR desktop; all fresh screenshots were inspected. The approved Collections v3 oracle remains 622,815 / 30,550 / 592,265 EGP, 39 evidence, 35 recommendations and zero unresolved references.

Do not treat this as production readiness: no new high-cardinality performance certification was produced after the low-disk recovery attempt, historical 1k–100k measurements remain bounded local evidence, two external Subledger regressions remain, and 17 F01–F50 rows remain owner-deferred. Do not declare `MODULE COMPLETE`, authorize production exposure or start P4. Disposable acceptance database `todir_sales_acceptance_real_20261204` and test clones were dropped; shared volumes and business databases were preserved.

## P5-SALES-02 — source contract hardening handoff (2026-12-03)

The design-only hardening is complete for this mission. Read the canonical specification and [source audit evidence](evidence/collections-acceptance/sales-source-contract-hardening.md) before any implementation. The exact source owner matrix covers Invoicing, Sales, POS, Projects, Service, financial facts, and Analysis. The next implementation agent must not read Invoicing tables directly or treat channel tables as financial truth.

Non-negotiable contract decisions now recorded: finalized receivable population; direct invoice/unknown origin support; anonymous POS exclusion; typed multi-level correction lineage; document/line separation; relationship gross versus correction-document net; explicit entity-wide, selected-branch, and branchless scopes; separate transaction currencies; currency-aware materiality; `Complete`/`PartialWithWarnings`/`NotReady`; and canonical mandatory evidence reservation before the 500-row evidence sampler.

Before implementation, obtain owner approvals for Invoicing capability/session and completeness, Finance date basis and net semantics, Product policy/concentration, Security scope/permissions, and Service charge-to-invoice identity. Add the required fixtures from the evidence note. Do not add production implementation, migrations, snapshot-v2 changes, frontend work, AI/ML, or P4 capabilities under this handoff. Design-only status is not runtime acceptance.

## P5-SALES-02R — design consistency closure (2026-12-03)

The prior hardening pass contained four discrepancies now corrected in the canonical specification and evidence: a mixed gross/net reconciliation equation; a Top-5 formula that was descriptive but lacked a small-population recommendation gate; an overbroad Direct classification for null source metadata; and an inaccurate description of Service second-charge behavior. The actual Invoicing path locks the source tuple and rejects a different idempotency key or payload hash with `invoicing.source_idempotency_conflict`.

The implementation agent must use specification section T as the contract authority. It defines `SalesAnalysisInvoicePage`, `SalesAnalysisLinePage`, all document/line/edge/coverage/session/cursor types, separate document and line pagination, and the session snapshot/watermark distinction. `DocumentDate` currently has the proven invoice index; `PostingDate` requires a later owner-approved plan/index proof. `txid_current_snapshot()` is session identity only, never a reusable watermark.

Owner approvals remain open and must not be represented as approved: Invoicing (capability, snapshot, coverage, lineage, watermark), Finance (date basis, net/gross/sign/FX/rounding), Product (materiality, minimum population, Top-5/HHI, growth wording), Security (scope/session/record access), and Service (recommended per-charge source identity). F26–F50 are design fixtures, not runtime results.

## P5-SALES-01 Sales intelligence readiness — 2026-12-03

The approved-readiness artifact is [SALES_PERFORMANCE_GROWTH_INTELLIGENCE_SPECIFICATION.md](SALES_PERFORMANCE_GROWTH_INTELLIGENCE_SPECIFICATION.md). It is a backend-only specification and source audit, not an implementation handoff. No frontend source was changed and no Sales analysis endpoint, result type, migration, worker registration or AI/ML capability was added.

The future implementation agent must use finalized receivable facts through an Invoicing-owned bulk read capability; it must not query Sales or Invoicing tables directly. The contract must expose canonical invoice/line identities, legal-entity/branch scope, lifecycle/dates, signed correction relationships, frozen amounts/currency context, source completeness, snapshot version and watermark. Direct invoices are in scope; quotations/orders/returns are not a second financial population.

Do not write production code until Invoicing Owner approves the source contract, Finance Owner approves the period basis and signed net definition, Product Owner approves `SalesMaterialityPolicyV1`, and Security/owners approve channel completeness and record-access scope. Preserve the existing Collections v3 behavior and legacy request/API contract through a typed definition-handler adapter. No frontend work belongs to this handoff.

Required implementation proof after approval: deterministic 25-fixture suite, overlapping-rule recommendation selection, contribution reconciliation, multi-currency separation/frozen-FX behavior, source completeness and watermark handling, tenant/legal-entity/branch isolation, bounded large populations, persisted result/evidence linkage, real PostgreSQL publication, architecture/release gates, and no regression to the Development Seed oracle `622,815 / 30,550 / 592,265 EGP`, `39` evidence, `35` recommendations.

## EA-P4-D-FE integrated frontend acceptance — 2026-12-02

The frozen accepted frontend (`7b0f2a671939aacddab50e0cf0825e20665322c3`) is verified against backend baseline `d7671d8fc08aa7b54a046d9ca143e7e28c0756d0` on fresh canonical disposable PostgreSQL `todir_ea_p4d_fe_20261202` (316 scripts, Development Seed `2026-10-10`) with zero Analysis/frontend code changes needed:
- Playwright `analysis-p4c-acceptance.spec.ts`: `REAL-1` PASS (`15.1s`) + `REAL-2` & `SIMULATED-3..5` PASS (`4/4 in 56.9s`).
- Real HTTP under `TODIR_ANALYSIS_SUBMISSIONS_ENABLED=false`: saved result `200` (`39` evidence, `35` recommendations), new submission `503 analysis.processing_paused`, and `/runs` + `/evidence` invalid cursor `400 analysis.cursor_invalid`.
- `architecture:frontend`, `localization:verify`, `api:drift`, `test:frontend`, and Vite build PASS; `frontend/modules/subledger/**` has 0 TS errors (1 external pre-existing TS error in `modules/support/pages/support-admin-page.tsx(426,61)`). Finance Owner approval, Product Owner acceptance, and P4 production certification remain open.

## P4-C frontend experience, resilience & integration closure — 2026-12-02

Against accepted backend baseline `a15646a59145cebbbeac6c8686877ff787cb371f` and fresh canonical disposable PostgreSQL `todir_ea_p4c_final_20261202`, P4-C frontend acceptance is closed in [p4-c-frontend-acceptance.md](evidence/collections-acceptance/p4-c-frontend-acceptance.md):

- Integrated `AnalysisRun.failureCode` and all P4 problem codes (`analysis.processing_paused`, `analysis.admission_capacity`, `analysis.idempotency_conflict`, `analysis.cursor_invalid`, `analysis.dataset_limit_reached`, `analysis.module_unavailable`) into plain localized business guidance and supported recovery actions.
- Added actor/membership/tenant/entity/cutoff-scoped `sessionStorage` uncertain-submission recovery preserving the exact `idempotencyKey` across reloads and paused-service recovery, cooperative cancellation pending/race-completion tracking, `cursor_invalid` reset recovery, legacy evidence full-population ambiguity fail-closed check, cross-page history/evidence deduplication, and `409` review note retention.
- Verified with `typecheck`, `architecture:frontend`, `localization:verify`, `api:drift`, `test:frontend`, production Vite build, real-stack + simulated Playwright (`5/5` in `analysis-p4c-acceptance.spec.ts`), and inspected screenshots (`artifacts/analysis-acceptance/p4-c/`). Shared `AppShell` backlog (desktop header clipping at 1280x720, tenant/user identity wrapping, language-switch wrapping, excessive mobile header height) is logged separately in `p4-c-frontend-acceptance.md`. Finance Owner approval, Product Owner acceptance, and P4 production-capacity certification remain open.

## P4-A backend performance handoff — 2026-12-02

The backend correction is intentionally narrow and backward-compatible. Analysis requests still return durable acknowledgement, statuses remain `Queued`, `Running`, `Completed`, `Failed` and `Cancelled`, cancellation remains cooperative, and idempotency/lease fencing/atomic publication remain unchanged. The claim scheduler now prevents a noisy tenant from consuming every available slot when another tenant has queued work; this is an engineering safety control, not a customer quota. Frontend code must not expose scheduler internals. The new evidence index affects only owner-side source-page planning and does not alter source truth.

The next frontend mission should use the existing result/evidence/recommendation contracts and preserve explicit run, saved-result, failure, cancellation and uncertain-retry semantics. P4-C remains responsible for full-population legacy-reference ambiguity, late-mutation scope isolation, saved-result reopening, real cancellation/failure retry flows, narrow-role resource access, scope-transition delays, mobile review interaction and real multi-currency/paginated evidence proof. P4-B owns disaster recovery and deployment/rollout controls. The local P4-A matrix is closed for its engineering scope: 1k/10k/20k retained, 50k and exactly-100k-total completed, and 100,040 source facts failed closed with `analysis.dataset_limit_reached` and no partial publication. This remains local evidence, not production capacity certification.

## Backend truth/reliability closure — 2026-12-02

The backend closure is recorded in [backend-truth-closure.md](evidence/collections-acceptance/backend-truth-closure.md). A fresh disposable migration/seed plus real API and AnalysisWorker run proved one persisted Completed run with result version 3, 39 evidence rows, 35 recommendation rows, exact EGP metrics, and `200` responses for run/result/evidence/recommendations. The backend fixes now enforce actor identity for `analysis.run.read_own`, fail-closed recommendation evidence linkage, independent rule-local recommendation selection with mandatory canonical evidence reservation, hard evidence limits, source completeness, durable queued cancellation, worker permit/shutdown handling, and database/schema readiness.

The final integrity gate reproduced the skew regression with 603 high-value overdue items, overlapping rules and nine smaller partially settled items. The corrected implementation selected 100 overdue and 12 partial recommendations, retained 109 distinct mandatory evidence identities, filled the bounded evidence set to 500 using the existing sampling order, and verified deterministic repeated selection and persisted evidence for every recommendation. Analysis passed 14/14, PostgreSQL publication 7/7, ArchitectureTests 23/23, and Release builds passed with zero warnings/errors. No frontend source was modified; the frontend agent should continue using the existing evidence/resource handoff and must not compensate for missing backend evidence in UI state.

The earlier UI observation of a queued history row and no recommendations is not reproduced by backend truth: it is a frontend stale/error/empty-state handoff. The frontend owner must refresh the selected run after completion, preserve legal-entity scope, and distinguish failed retrieval from a valid empty result. This remains a backend-to-frontend handoff; no frontend source was changed in this backend mission. Finance/domain owner approval remains outstanding.

## P4-A environment and performance closure — 2026-12-02

`todir-postgres-1` was recovered by restart without deleting its persistent volume. Docker inspection showed exit code `255`, `OOMKilled=false`, no restart policy and no explicit container memory limit; PostgreSQL logs showed WAL recovery and a successful ready state, not a database panic. The original five-clone preparation pattern was replaced with lazy one-clone-per-scenario preparation plus bounded source/publication/resource telemetry in `backend/Tests/Performance/analysis-mixed-load-benchmark.ps1`.

Fresh canonical DbMigrator/Development Seed acceptance used `todir_p4ar_final_20261202`, 313 ordered scripts from 29 manifests, and the real API plus AnalysisWorker. The run completed with `622,815 EGP` gross open/due/overdue debit, `30,550 EGP` open credit, `592,265 EGP` signed net open/due, 39 evidence rows, 35 recommendations and zero unresolved evidence references. The planning baseline is restored to its historical applied checksum and the existing idempotency forward-fix remains additive; the P4-B existing-schema upgrade passed without journal mutation.

No frontend source or frontend test was modified. Do not claim full P4, production-scale capacity, finance-owner approval, new analytical capability, P4-B, or P5 from this closure.

## P4-B backend handoff — 2026-12-02

The backend correction is ready for frontend integration on the additive run DTO/error semantics: same-actor retries return the persisted status, cross-actor idempotency keys fail without disclosure, pause/capacity are operational `503` codes, malformed cursors return `400 analysis.cursor_invalid`, and `failureCode` is safe to display through existing error mapping. The worker registers Ledger, reports disabled readiness as `503`, revalidates lifecycle before publication, and cannot publish when the stored module/legal entity is unavailable. The database forward-fix revokes PUBLIC claim/lease execution. No frontend source or test was changed.

P4-B-R runtime evidence now includes RabbitMQ-connected startup and interruption/recovery, encrypted logical backup, isolated restore and post-restore API health. The restored proof retained 51,002 history rows across two tenant/legal-entity scopes, 39 evidence rows, 35 recommendations, one result and one review; the clean Development Seed oracle remains 622,815 / 30,550 / 592,265 EGP with 39/35 resources. The focused gates are Analysis 18/18, Security 7/7, Architecture 23/23 and Release 0 warnings/0 errors.

This handoff is not a production sign-off: the large-history graph is bounded to representative persisted history, not fabricated financial results for every row; a complete production role/membership recovery matrix, infrastructure rollback exercise, contractual RPO/RTO and finance-owner approval remain open. Redis invalidation was unavailable locally while PostgreSQL remained authoritative. Do not start P4-C or P5 from this handoff. Frontend must preserve the existing additive contracts and must not compensate for missing production evidence in UI state.

## P4-B-F backend closure handoff — 2026-12-02

Backend closure is complete for the local release-candidate engineering scope. The API resolves same-actor idempotent work before pause/capacity admission, validates actor/membership/tenant/legal-entity/request-hash identity, and returns stable existing status without disclosing another actor's run. The API submission switch and worker enable switch are independent; worker readiness is runtime-heartbeat based. Active identity/membership joins, scoped cursor guards, and the cache ordering forward-fix are included. No frontend source or test was modified.

Fresh final oracle: database `todir_p4bf_final_20261202`, 316 scripts, cutoff `2026-12-02`, run `01a23853-bbf3-72bf-a6da-e0508e8b8bf7`, `Completed/Completed`, `622,815 / 30,550 / 592,265 EGP`, `39` evidence, `35` recommendations, zero unresolved references. Real HTTP returned `200` for run/result/evidence/recommendations; cross-tenant result was `403`, malformed cursor `400`, paused new work `503`, paused existing retry `202`, and changed-hash retry `409`. Redis acceptance was `12/12`; Analysis `19/19`; Security `7/7`; Architecture `23/23`; Release `0` warnings/`0` errors.

Performance handoff: repeat artifact `artifacts/performance/analysis-mixed-load/ea-p4bf-repeat-c/analysis-mixed-load-20261202213907_30352_5a760876.json` records Scenario C `120/120`, zero errors, `p50/p95/p99 189.16/250.35/269.17 ms`, `40.63 RPS`, 20,427 source facts, 500 evidence and zero unresolved references. Preserve historical `496.76`, `774.95` and `3304.93 ms` P99 values; local budgets are a regression investigation aid, not an SLO.

Frontend integration remains additive and unchanged. Production RPO/RTO, external IdP recovery, infrastructure rollback/canary, Finance Owner approval, Product Owner acceptance and full module completion remain separate gates. Do not start P5.

## Frontend final integration closure — 2026-12-02

Against accepted backend baseline `94d4e9ab22caf76257b8abf81e4b9b807a88d5d4` and fresh canonical disposable PostgreSQL `todir_ea_p3_final_20261202`, the frontend integration acceptance gate is closed:

- Multi-currency metrics are grouped by `currency` (`groupMetricsByCurrency`) without omitting secondary currencies or aggregating across currencies.
- Paginated history and evidence use `useInfiniteQuery` with `tenantId`, `legalEntityId`, and permission-fingerprint query keys, `AbortSignal` cancellation, fail-closed `effectiveAccess` evaluation (`?? false`), and idempotency-key preservation across uncertain retries.
- Linked recommendation evidence resolves strictly by canonical pipe-separated `sourceType|sourceItemId` across bounded pages (`useLinkedRecommendationEvidence`).
- All 6 static/unit/build gates (`typecheck`, `architecture:frontend`, `localization:verify`, `api:drift`, `test:frontend`, `build`) and real-stack Playwright `5/5` passed. Finance/domain owner approval and P4 production capacity remain open.

## Current P3 checkpoint — 2026-11-30

P2 foundation remains accepted, and the authorized P3 Collections Pilot business validation is engineering-complete on `dev`, with phase status `READY_FOR_FINANCE_OWNER_APPROVAL`. A fresh disposable PostgreSQL 18.6 database `todir_p3_final_corrections_20261129` completed 289 migrations and Development Seed without compatibility SQL. Analysis reliability passed 10/10, Directory passed 11/11, Subledger authorization compatibility passed 3/3 plus the real PostgreSQL snapshot test 1/1, and security passed 7/7. Definition v3 separates gross debit, open credit and signed positions. The Subledger source now holds one bounded RepeatableRead read-only snapshot across all pages; Directory identity is explicitly a separate read. The hardened platform harness completed diagnostic `210/210` and two controlled repetitions of `6,600/6,600` with zero errors and zero maximum lock waits. See `evidence/collections-acceptance/collections-business-acceptance.md`, `collections-financial-consistency-correction.md` and their JSON records, plus retained P0/P2 evidence.

The 2026-12-02 closure correction supersedes the earlier unqualified resource-read composition: run history/status may use history or own-run policy, but published result, evidence and recommendation resources require their own declared permissions. The owning frontend now carries legal-entity scope through these reads, clears a selected run when the entity changes, hides the internal source watermark from ordinary users, and renders bilingual evidence/recommendation explanations. This correction does not change financial ownership, definition v3 arithmetic, the advisory-only boundary, or the outstanding finance-owner approval gate.

The broader Subledger suite is 39/41 because two pre-existing large-scale fixture assumptions fail; they are recorded as external and were not changed. This does not block the P2 Analysis acceptance. Production-capacity certification and customer-scale datasets remain a later performance mission. RabbitMQ was verified healthy in the isolated smoke runtime, while the matched local load comparison recorded the broker unavailable/degraded path; PostgreSQL remains the durable Analysis job source.

## Startup checklist

1. Confirm branch `dev`, current SHA, worktree status and preserve unrelated changes.
2. Read this README, `CURRENT_STATUS.md`, `DECISION_REGISTER.md`, `ARCHITECTURE_APPROVAL_BRIEF.md`, `PILOT_SPECIFICATION.md`, and the applicable module pack.
3. Confirm the owner decisions remain `APPROVED` in the Decision Register; P3 still needs financial/domain owner acceptance of signed display semantics and the cash KPI deferral.
4. Reconcile current manifests, `backend/Api/Program.cs`, `backend/Worker/Program.cs`, effective access, entitlement/lifecycle and DbMigrator. Do not trust illustrative routes as implemented.
5. Revalidate the approved Subledger read contract and temporal semantics against current code.

## Closeout checklist

- Do not modify production business logic to make an Analysis test pass.
- Run migration/seed on a disposable database and verify RLS/authorization with real API and frontend paths.
- Prove no implicit run and idempotent explicit run.
- Prove immutable history, provenance, evidence authorization, retry/lease/cancel/restart and tenant/entity/branch isolation.
- Capture statistically meaningful p50/p95/p99 only with sample size, errors, concurrency, dataset size and environment; label shared-host variance and do not convert local pilot measurements into production capacity claims.
- Inspect every fresh browser/evidence artifact after the last change.
- Update the pilot specification, acceptance matrix, manifest and checksums in the same commit.
- Stage only task-owned files; preserve untracked user changes; push one commit to `origin/dev` over SSH.

## Non-negotiable prohibitions

No global AI navigation, automatic runs, arbitrary SQL/table exports, cross-module writes, duplicate financial truth, RLS weakening, autonomous business command, Python/vector/DWH/new broker without a new approved ADR, P1/P2 expansion, or false claim that Development Seed proves production capacity.

## P5-SALES-02R1 final backend contract-closure handoff — 2026-12-03

Status: `COMPLETE_FOR_FINAL_CONTRACT_CLOSURE` for the documentation/source-audit scope. Sales implementation remains `DESIGN_HARDENED_NOT_READY_FOR_IMPLEMENTATION`.

The canonical specification and evidence now close five edge gaps: independent per-channel source coverage on document/line/session surfaces; stable document and optional line correction identities with multi-level fail-closed lineage; trusted actor/membership/tenant/entity/branch/permission context based on existing authorization contracts; F02 trusted direct provenance versus F41 unknown legacy origin; and a privacy-minimal immutable customer display projection from Invoicing frozen party evidence. No production C#, frontend, migration, snapshot-v2, API, worker or runtime change was made.

The next backend implementation mission must obtain explicit owner approval before coding. Invoicing must approve bulk source coverage, durable watermark/session behavior, and line/correction provenance; Finance must approve date basis and signed net/gross/rounding semantics; Product must approve materiality, minimum population, Top-5/HHI and recommendation wording; Security must approve trusted authorization, scope, visibility and PII; Service must approve charge-to-invoice identity and multi-charge workflow. Current `invoice_relationship` is document-level, so any implementation must suppress unproven line correction attribution rather than infer it.

The frontend agent may use the contract as a design handoff only after approvals. It must not create substitute source coverage, customer labels, lineage or financial totals in the UI, and no frontend source was changed by this mission.

Final acceptance verified three review concerns. Source Coverage and Branchless Authorization were contractual blockers in the prior wording and are now corrected: coverage has explicit finalized-receivable denominators/reconciliation, and branchless documents require trusted legal-entity/tenant scope. Historical Customer Identity versus Current Display Authorization is non-blocking and verified: immutable invoice identity never bypasses current result/entity permission, while denied display never removes financial facts. No P5-SALES-02R2 is created.

## P5-SALES-03R backend handoff — 2026-12-03

Backend technical acceptance is **PASS for the executable scope** from starting SHA `647dea91d6c1e12377d1dc0bd0e9fc1bf8f03c1e`. The implementation adds `sales-intelligence` v1 to the shared Analysis registry, owner-controlled normalized commercial-sales sessions in Invoicing and POS, conservative completion/source predicates, branch narrowing, separate currencies, independent source watermarks, canonical evidence reservation and the publication hard limit of 500 rows. No frontend source was changed.

Frontend handoff contract: consume the existing Analysis result/evidence/recommendation endpoints only after API contract review; do not derive sales totals, channel attribution, completion state, POS invoice exclusion, returns, payment mix, or source coverage in the frontend. Treat `SalesAnalysisDetailsDto`, source coverage status/warnings, suppressed metrics and independent watermarks as backend truth. The UI must expose incomplete/unsupported coverage and must not present disabled recommendations as available actions.

Current independent unit oracle: 1,000 direct + 500 anonymous POS + 800 named POS − 100 completed return = 2,200 EGP. The named POS invoice, credit note/refund and failed 400 EGP checkout are not additional revenue. The evidence stress fixture retains a selected lower-value recommendation under a 500-row bound.

Completed final gates: Analysis 21/21 including PostgreSQL integration/publication tests, Invoicing 18/18, POS 32/32, Subledger compatibility 1/1, Architecture 23/23, API contract gates 4/4, fresh migration/seed gate 1/1, format verification, and Release solution build 0 warnings/0 errors. Real Sales publication run `01a23ce7-3b80-78b7-9676-5df5b9bc99ac` reconciled to 2,200 EGP with 6 persisted evidence rows, 2 recommendations and zero unresolved references. Real Collections run `01a23ce7-9a6a-78b1-81f1-7aaf56e9465b` preserved 622,815 EGP debit, 30,550 EGP credit, 592,265 EGP signed net, 39 evidence and 35 recommendations with zero unresolved references. Service multi-charge lineage, Finance date/correction semantics, Product materiality/recommendation policy and Security permission freeze remain owner decisions; no P4 work is authorized.

## P5-SALES-04 backend readiness handoff — 2026-12-03

Status: **READY FOR OWNER APPROVAL AND FRONTEND HANDOFF** from starting SHA `55a76289b904b4b4832a04e73282b2a0c8551f00`. No frontend source or test changed. The backend now exposes Sales Intelligence definition version 2 with currency-separated summaries, stable dimensions, explicit completeness, independent source/period coverage, date-basis and equal-length period fields, session metadata, and fail-closed recommendation/evidence publication.

Frontend consumption rules: use the persisted `currencySummaries`, `dimensions`, `coverage`, `completeness`, `sourceMetadata`, warnings and evidence/recommendation resources as backend truth. Do not calculate Sales totals, duplicate exclusion, source completeness, date comparisons, recommendation eligibility, or evidence identity in the client. Render suppressed recommendations as unavailable state, not as an empty successful policy result. Keep source/session/watermark details behind business-friendly copy; no technical identifiers or PII are required for the decision surface.

Runtime handoff evidence: Sales run `01a23d15-4e69-7667-8b20-ec74c441d37f` = 2,200 EGP, six evidence rows, recommendations suppressed by incomplete source boundary; fresh Collections run `01a23d1b-2b81-70ca-a6d0-7b055f2eeb7f` = 622,815 / 30,550 / 592,265 EGP, 39 evidence, 35 recommendations, zero unresolved references. Owner decisions still required are durable source marker/denominator, Finance date and correction semantics, Product materiality, Security source permissions, atomic cross-source policy and Service multi-charge identity. This handoff does not declare `MODULE COMPLETE`, authorize P4 or authorize frontend implementation before owner approval.

## P5-SALES-05 final backend/product acceptance closure — 2026-12-03

Status: **NOT COMPLETE** from starting SHA `432e53eab36a41c32b97cec8d38a901f272dd181`. No frontend source or test changed.

The correction is implemented in the Analysis/Invoicing/POS backend and verified against the real Sales fixture and clean Development Seed Collections oracle. Definition `sales-intelligence@3` defaults to DocumentDate, keeps currencies separate, includes anonymous and named POS exactly once, excludes POS-origin invoice/refund duplicates and failed checkout states, and preserves UnknownLegacyOrigin. Recommendation selection is independent per rule, mandatory canonical evidence is reserved and deduplicated before the deterministic fill, and no more than 500 evidence rows can publish. Every recommendation in the persisted comparison run resolves to persisted evidence.

Verified runtime identifiers:

- Sales full-range run: `01a23d50-b59c-74d7-8073-659297532978`, 2,200 EGP, six evidence rows, no comparison recommendations.
- Sales comparison run: `01a23d50-4b68-7a76-9902-a3275befe5ab`, five recommendations, one persisted return evidence row, zero unresolved references.
- Collections v3 oracle: `01a23d52-12a5-79fb-9f66-342a03020a8d`, 622,815 / 30,550 / 592,265 EGP, 39 evidence, 35 recommendations, zero unresolved references.

Final gates: Analysis 26/26, Invoicing 18/18, POS 32/32, Security 7/7, Sales authorization/RLS 2/2, Architecture 23/23, Subledger compatibility 1/1, Release solution build 0 warnings/0 errors, format PASS, and migration-only verification 315/315 scripts. API composition is 4/5 because an unrelated unauthenticated rate-limit fixture returns 401 rather than 429. A populated immutable fixture also rejects a seed rerun at `invoicing.finalized_immutable`; fresh disposable seed remains the valid seed oracle.

Remaining owner decisions are Finance date/correction semantics, Product materiality/recommendation policy, Security source/permission freeze, and Service multi-charge identity. Resolve or waive the unrelated API fixture before declaring final repository acceptance. The frontend agent may not start implementation from this handoff, and `MODULE COMPLETE` is not authorized.

## P5-SALES-05 resume closure — 2026-12-03

Status: **NOT COMPLETE**. The branch was already at `23bbbf76d50d9ffc5ed338159baf0d168b032dbe` when this resume was applied; the contractual mission baseline remains `46036a1fd446edd2f1bfafa644878998bed6a67e`. No frontend source was changed by this resume; existing unrelated frontend worktree changes were preserved.

Fresh backend evidence after the correction:

- Sales full-range API + AnalysisWorker run `01a23db8-4b9e-71e9-8762-1ae36ca75c91`: definition 3, **2,200 EGP**, 6 evidence rows, 0 unresolved references.
- Sales comparison run `01a23db8-a2be-758b-a753-5f91cefd69e9`: 7 recommendations, period-qualified current/previous evidence, 0 unresolved persisted references by SQL.
- Clean Development Seed database `todir_sales05_resume_clean_20261203`, run `01a23dbb-dc5a-76c9-bebc-2b6e44cc49b8`: **622,815 / 30,550 / 592,265 EGP**, 39 evidence, 35 recommendations, SQL unresolved count 0.
- `DevelopmentSeedRunsTwiceOnFreshDatabaseWithForcedRls`: 1/1; canonical migration/seed output verified 315 scripts.
- API rate-limit root-cause test: 1/1 after using the anonymous webhook surface; the previous 401-before-limiter fixture was corrected in the test rather than weakening authorization.
- Subledger latency baseline at detached `46036a1f` and final candidate: both 2/2 fail with actual 0 suggestions versus expected 3/1 across 8 warmups. No Subledger source/test was modified.

The final remaining gates are the requested 1k/10k/20k/50k/max Sales performance matrix, complete F01–F50 evidence record, and final documentation checksum/push verification. CI run `47185638925` was inspected and is Cancelled at the repository-validation 30-minute execution limit; it is not dedicated Sales evidence. Do not authorize frontend implementation or `MODULE COMPLETE` until the remaining gates are closed.

## P5-SALES-05 final rerun — 2026-12-03

After the bounded-fingerprint correction, Release API + AnalysisWorker full-range run `01a23dd3-2f1d-70fc-9b43-44a09880be74` completed with the exact **2,200 EGP** Sales oracle, 6 evidence rows and 0 unresolved references; comparison run `01a23dca-c620-747a-9b73-ad846c6bf8ac` completed with 7 recommendations and 0 unresolved references. A fresh clean seed database `todir_sales05_final_collections_20261203` produced run `01a23dcb-07b4-78d7-b39a-d5373ec00fe9` with the exact Collections oracle `622,815 / 30,550 / 592,265 EGP`, 39 evidence, 35 recommendations and SQL unresolved count 0. Source metadata now exposes a bounded population fingerprint; it does not claim a durable change marker without owner invariants.

Final verification after this source change: Analysis 29/29, CommercialSalesAnalyzerTests 9/9, Invoicing 18/18, POS 32/32, Architecture 23/23, Security 7/7, Sales authorization/RLS 2/2, API rate-limit 1/1, Release build 0 warnings/0 errors, and fresh seed idempotency 1/1. The Sales 1k/10k/20k/50k/max matrix and complete F01–F50 runtime record remain not executed; existing P4 Collections performance evidence is not represented as Sales evidence. Status remains **NOT COMPLETE**.

## P5-SALES-05 final backend handoff — 2026-12-04

The final backend evidence now includes the dedicated Sales performance matrix and the complete F01–F50 execution record. The canonical real-stack Sales run is `01a23e3d-29dc-7047-ae4b-ab2795454247` with **2,200 EGP**, six persisted evidence rows and zero unresolved references. The clean Development Seed Collections v3 run is `01a23e3d-6d8c-7a17-b718-668b3935842b` with **622,815 EGP** gross open/due/overdue debit, **30,550 EGP** open credit, **592,265 EGP** signed net open/due, 39 evidence, 35 recommendations and zero unresolved references.

The dedicated Sales matrix used the real API, separate AnalysisWorker and disposable PostgreSQL at 1k/10k/20k/50k/100k. All five runs completed; each persisted 500 evidence rows, seven recommendations and zero unresolved references. Worker phase logs now separate extraction, aggregation, selection, evidence, and publication. The 1k control proved worker concurrency 2 and cooperative cancellation (`Completed`, `Cancelled`, cancel `202`). See `evidence/collections-acceptance/sales-performance-matrix.md` and `sales-f01-f50-execution.md`.

The implementation separates population-boundary proof from durable freshness, freezes policy per execution with a reproducible fingerprint, isolates missing currency/rule policy, uses High > Medium > Low priority, and retains canonical mandatory evidence reservation before deterministic sampling. `DurableChangeMarker` remains null and no durable change-detection claim is made. Required source omissions remain `NotReady`.

Status remains **NOT COMPLETE**: Finance/Product/Security/Invoicing/Service owner decisions are open, and the unchanged Subledger latency baseline remains 2/2 fail (actual 0 versus expected 3/1). No frontend source changed; no P4 work or `MODULE COMPLETE` authorization is implied.

## P5-SALES-05 final gate rerun — 2026-12-04

The final runtime checks are now recorded after the disposable PostgreSQL `erp_app` role was restored to the approved development credential:

- `SalesIdentityAuthorizationAcceptanceTests` — **1/1 PASS**, real API/database authentication and isolated Sales order authorization/fulfillment.
- `ApiCompositionTests` — **5/5 PASS** with the required seeded-runtime password, including 429/Retry-After rate limiting.
- `dotnet format whitespace backend/Backend.sln --verify-no-changes --no-restore` — **PASS**.
- `manifest.json` parsed successfully and all **107** documentation checksum entries verified.

This does not change the overall status: owner decisions and the unchanged external Subledger latency regressions remain open. No frontend source changed and frontend implementation remains unauthorized.

## P5-SALES-05 targeted backend release handoff — 2026-12-04

Starting SHA: `6a3236bace369d021183087095dc914090d86260`. The supported backend development contract is definition `sales-intelligence@3` on the existing Analysis API, with `DocumentDate` default, separate currencies, explicit completeness/source metadata, canonical evidence references, hard 500 evidence cap, and independently scoped `analysis.sales-intelligence.*` permissions. Actual sanitized response shape and nullable fields are frozen in the specification section “Authoritative v3 frontend contract”.

Fresh runtime identifiers: Sales `01a23e5c-cc50-73a8-905c-5471ebc34333` (2,200 EGP, 6 evidence, unresolved 0), Collections `01a23e5d-1ae8-7fe6-9db0-8362791502c8` (622,815 / 30,550 / 592,265 EGP, 39 evidence, 35 recommendations, unresolved 0). Real permission-revocation probes returned 403 for Sales run/result/evidence/recommendation resources. F04/F11/F49 now have executable assertions; customer label privacy is fail-closed.

Release-readiness is **NOT COMPLETE**. Financial/security blockers outside the correction are the unproven durable source watermark/denominator, unresolved historical FX and product materiality/concentration approvals, and Service multi-charge attribution workflow. The external Subledger latency baseline remains 2/2 failed (actual 0 versus expected 3/1). The calibrated 100k local repetition timed out after evidence under PostgreSQL resource exhaustion, so the supported local envelope is bounded and not a production capacity claim. Frontend development may continue only on the supported contract in its isolated worktree; production exposure and MODULE COMPLETE remain prohibited.

## P5-SALES integrated product acceptance closure — 2026-12-04

The integrated worktree contains the Sales Intelligence frontend on the frozen v3 contract. It uses the existing Analysis API only; no parallel Sales endpoint, frontend financial formula, live Directory relabeling, or unsupported PostingDate creation flow was added. Review values match Backend (`Accepted`, `Rejected`, `Deferred`), recommendation evidence uses `evidenceReferences`, and history is definition-scoped with `code=sales-intelligence`.

Fresh static evidence after the last change: typecheck PASS; frontend tests **319/319**; frontend architecture and localization PASS; API drift **64/64 paths**; Vite build PASS; Backend Release build 0 warnings/0 errors; Commercial Sales Analyzer **15/15**; Collections Analyzer **7/7**; Architecture **23/23**. The frontend source is not yet real-stack accepted: Playwright against the actual API/worker/PostgreSQL, mobile/RTL/English inspection, permission revocation, cancellation, and review persistence must be rerun on a healthy disposable stack.

Environment blocker is concrete: Docker Desktop processes remain present, but `com.docker.service` is stopped and Docker Engine `/version` plus `/containers/json` return HTTP 500. Port 15432 is not treated as PostgreSQL proof. No shared volume, business data, RLS policy or credential was altered. The full Analysis project’s 14 environment-gated failures are recorded as failures caused by missing connection variables, not waivers.

Handoff status is **NOT COMPLETE**. Frontend development may continue on this supported isolated contract, but production exposure remains prohibited until a healthy disposable PostgreSQL/API/AnalysisWorker stack produces fresh integrated evidence and the owner/external blockers are resolved or explicitly governed.

## P5-SALES local recovery and final acceptance handoff — 2026-12-04

The local Docker/PostgreSQL environment was recovered without destructive intervention. `todir-postgres-1` was started from its existing persistent volume, completed WAL recovery and became healthy. A fresh template0 database completed 315 canonical migration scripts and Development Seed with separate admin/runtime credentials, then was removed as disposable evidence.

Fresh local identifiers and results:

- F49 passed on fresh template0-migrated `todir_sales_local_20261204062547`; after the seed-safe cursor assertion correction, the rebuilt Analysis PostgreSQL suite passed **37/37** against migrated local PostgreSQL. The cursor test is valid against both the raw Development Seed’s empty finalized population and populated fixtures; it retains uniqueness and foreign-cursor assertions when rows exist.
- Sales API + AnalysisWorker run `01a23f51-af21-7cb5-ae50-38cb2061a498`: **2,200 EGP**, 6 evidence, 0 unresolved.
- Collections v3 API + AnalysisWorker run `01a23f52-05ad-794b-96dc-80287f9ffd0e`: **622,815 / 30,550 / 592,265 EGP**, 39 evidence, 35 recommendations, 0 unresolved.
- Sales permission revocation: history, create, result, evidence, recommendation, own-run and cancel boundaries all returned **403** after removing the corresponding scoped permission, then were restored.
- Follow-up review-boundary probe `sales-runtime-20261204064523_afb89991` used one persisted evidence-linked disposable fixture because the exact Sales oracle emitted no recommendations; revoking `analysis.sales-intelligence.recommendation.review` returned **403**, and the restored-permission review completed before disposal. The fixture was not used for financial totals.
- Frontend real-stack Playwright: **3/3 PASS** against local Vite/API/Worker/PostgreSQL. The run covered no implicit execution, real publication, review persistence, 409 recovery, English desktop, Arabic desktop, 390px Arabic mobile and secondary-entity empty isolation. Fresh screenshots were inspected.

The local performance attempt reached worker publication at 1k/10k/20k mixed invoice/POS workloads but did not produce a complete new matrix report after free disk fell to approximately 492MB. Historical bounded 1k–100k artifacts remain explicitly non-production evidence. Do not claim a new performance pass or capacity envelope from this attempt.

Supported backend development contract remains `sales-intelligence@3`: DocumentDate-only new runs, separate currencies, nullable-safe v3 contract, canonical `evidenceReferences`, definition-scoped `analysis.sales-intelligence.*` permissions, deterministic mandatory evidence reservation and hard 500 evidence cap. Remaining release blockers are the unchanged external Subledger 2/2 baseline failures (actual 0 vs expected 3/1), owner decisions for durable source watermark/denominator, historical FX/materiality/concentration and Service multi-charge attribution, and complete fresh high-cardinality performance evidence. Status remains **NOT COMPLETE**; production exposure, P4 and `MODULE COMPLETE` remain prohibited.

## P5-SALES runtime recovery and final acceptance — 2026-12-04

The recovery pass started from `d6f496946902918cd75b5c22a15be84c34f38319` with a clean `dev` worktree. It corrected the missing `analysis.sales_population_limit` localization mapping, rejected new Sales `PostingDate` requests at both backend boundaries, declared the definition-scoped permissions in the Analysis module manifest, and repaired the pre-existing Sales OpenAPI drift for order return eligibility.

Fresh static/unit gates after those changes: CommercialSalesAnalyzer **16/16**, F04/F11 **2/2**, Invoicing **18/18**, POS **32/32**, Architecture **23/23**, frontend **319/319**, typecheck/architecture/localization/API drift, OpenAPI Sales **23 paths**, Release build **0 warnings/0 errors**, Vite build and format verification all pass. The full Analysis project is **23 PASS / 14 environment-gated failures**; F49 was invoked and stopped at its required PostgreSQL connection guard.

Docker recovery was attempted without deleting volumes or changing credentials/RLS: SCM start returned `Access is denied`; WSL shutdown/relaunch did not restore the engine; logs continue to report `192.168.65.7:2376 no route to host`; `com.docker.service` remains stopped. Native PostgreSQL was not substituted without the approved disposable admin/runtime credential pair. Therefore current API/Worker/browser acceptance, fresh Sales and Collections publication, F49, and current history/cursor/revocation probes remain open. Existing accepted oracles remain 2,200 EGP Sales and Collections 622,815 / 30,550 / 592,265 EGP with 39 evidence, 35 recommendations and zero unresolved references.

The authoritative F01–F50 table was independently counted at **33 PASS/PASS FOR SOURCE CONTRACT rows and 17 `DEFERRED_OWNER` rows**. Full recovery evidence is [sales-runtime-recovery-acceptance.md](evidence/collections-acceptance/sales-runtime-recovery-acceptance.md). Status remains **NOT COMPLETE**; production exposure, P4 and `MODULE COMPLETE` remain prohibited.

## P6 durable execution ledger — 2026-12-05

**Authorized scope:** resume the Enterprise Analysis mission from `3773ee8e2bbd52f8d4b5af4456877345f4535860`; complete Subledger correction proof, Sales F01–F50 engineering coverage, financial/source integrity, Service/Invoicing integration, real-stack browser/API/worker/database/security/performance/rollout verification, evidence and release gates. No production deployment.

**Completed and verified:**

- Subledger full regression: **42 passed, 0 failed, 0 skipped**. Root cause of the historical `0 versus 3/1` expectation failures was deterministic fixture/setup mismatch, not a weakened contract or changed source ownership.
- Invoicing recursive correction-lineage source guard and real PostgreSQL cycle/branch fixture: focused 1/1; complete Analysis suite **45/45**.
- F01–F50 current disposition: **48 PASS/PASS FOR SOURCE CONTRACT**, F02 and F14 only `DEFERRED_EXTERNAL`. Missing engineering fixtures were implemented and executed; descriptive concentration diagnostics remain descriptive without an invented policy threshold.
- Service/Invoicing real acceptance: same-key retry returns the same invoice and one source invoice; different second charge is retryable and creates no silent second source invoice.
- Real browser acceptance: populated recommendation review and genuine empty/suppressed recommendation scenarios are separate and both pass; final Playwright **2/2**; fresh screenshots were inspected for Arabic RTL, English LTR and mobile overflow.
- Final local gates: Analysis 45/45, Invoicing 19/19, Service 1/1, Security 7/7, Architecture 23/23, Debug/Release builds 0 warnings/errors, frontend 319/319, typecheck, architecture/localization, API drift 64 paths, migration policy 319 SQL files and release controls 73.
- Final Sales performance evidence: repeated 1k/10k/50k measurements plus final 100k, high-cardinality workload/resource/query-plan capture, concurrent cancellation control and zero unresolved publication references.
- Migration-forward verification: **316 ordered scripts**, including direct-source constraint acceptance; no production deployment.

**Last meaningful change:** recursive source-lineage validation and its disposable integration fixture passed; then the P6 evidence/status ledgers were updated.

**Unfinished / external:** F02 trusted provenance persistence for legacy null-source direct invoices; F14 Finance-approved historical FX snapshot/rate-purpose semantics; Invoicing approval of durable monotonic source marker/denominator and charge tax-treatment exposure; Service approval of stable multi-charge identity/workflow. These are locked external contracts, not routine owner questions and not missing fixture waivers.

**Current delivery state:** `BLOCKED` only on the precise external contracts above. All independent engineering work and applicable local verification are complete. Do not deploy production or report `MODULE COMPLETE` without those approvals and a fresh final gate after any resulting change.

## P7 — Permanent UX governance and Sales Analysis correction checkpoint — 2026-12-05

**Authorized scope:** continue the same Enterprise Analysis mission from `3773ee8e2bbd52f8d4b5af4456877345f4535860`, while applying the newly issued permanent Product Design, UX and Market Language governance. No production deployment.

**Completed in this continuation:** the governed manuals, frontend skill references, Analysis skill, profile, and canonical Analysis UX/API documents now encode context inheritance, field necessity, meaningful-choice selectors, semantic market-language review, truthful lifecycle states, and seven blocking Product/UX gates. Sales Analysis now inherits one legal entity/branch, removes redundant company/date-basis/definition-version inputs, uses canonical labels, deep-links tabs/filters, and keeps populated recommendations separate from genuine empty/suppressed states. Focused Sales unit tests **19/19**, typecheck, and localization verification pass after the changes.

**Unfinished:** run fresh real API/PostgreSQL/AnalysisWorker browser scenarios and inspect the resulting Arabic/English/responsive evidence. The final static gates now pass after the last shell CSS correction: typecheck, architecture/localization, frontend **321/321**, API drift **64 paths**, Vite build, release controls **73**, and `git diff --check`. The existing external contract blockers remain unchanged: F02 trusted provenance, F14 Finance FX semantics, Invoicing durable marker/denominator and charge tax treatment, and Service multi-charge identity/workflow.

**Last meaningful change:** Sales Analysis shell/context and UX contract correction plus permanent governance appendices.

**Next executable action:** recover an authorized local Docker/PostgreSQL Engine, then run the fresh real-stack populated and genuine empty/suppressed browser scenarios and inspect their evidence. Evidence captured before these changes is not sufficient for the final gate.
