# P5-SALES — Runtime Recovery and Final Acceptance Evidence

Date: 2026-12-04  
Baseline: `1bee705deffad1cae405627472b3fb1f350902d1`  
Status: `NOT_COMPLETE`

## Local acceptance baseline freeze — 2026-12-04

The final disposable PostgreSQL rerun used `todir_sales_analysis_freeze_20261204` with separate `erp_app` and `postgres` connections after canonical migration/seed. The complete Analysis suite passed **39/39**. The effective supported local Sales limit is **10,000 total facts**, configured in tracked `backend/appsettings.json` (with the local Development override matching it) and proven by the default-limit regression rejecting 10,001 facts; prior 100,000 artifacts remain historical diagnostics only.

Isolation remains non-production and definition-scoped: the real browser route `/sales/analysis/intelligence` was exercised with Sales permissions, and wrong-entity backend requests were denied for run, result, evidence and recommendation resources while foreign history excluded the run. The two Subledger failures remain external baseline defects and are recorded separately.

## Final local scope closure — 2026-12-04

The local environment was healthy for the final bounded work. Fresh real API/AnalysisWorker performance runs completed at 1k/5k/10k generated invoice documents (actual facts 1,056/5,252/10,497) with the 500 evidence cap and zero unresolved references. The configured 500-fact run rejected before publication. See [sales-performance-matrix.md](sales-performance-matrix.md) for phase and resource measurements.

The browser test passed **1/1** and added history, same-key idempotency, cancellation, legal-entity history isolation and direct resource isolation. The scope-extension fixture main run `01a2410f-3a20-7ef4-b0d6-15c896f6ae64` persisted 2,200 EGP, 8 evidence, 2 recommendations and zero unresolved references; the accepted canonical 7/5 Sales evidence remains unchanged in the retained oracle record. The backend scope correction applies the legal-entity header to run, review and direct run-resource access.

Historical FX and durable change tracking remain explicitly deferred, unknown legacy origin remains conservative, Service multi-charge billing remains a separate governed dependency, and the two external Subledger defects remain open. This local closure does not claim production capacity or `MODULE COMPLETE`.

## Local acceptance-only closure follow-up — 2026-12-04

The recovered local PostgreSQL engine was used again after the prior record above. This follow-up is the current executable evidence for the remaining Sales runtime, cursor, snapshot and browser gates; it does not reopen product policy or authorize production exposure.

### PostgreSQL source-session proof

- The focused cursor/F49 tests passed **2/2** on disposable database `todir_sales_acceptance_f49_20261204`, cloned from the migrated Development Seed and dropped after the run.
- The complete Analysis PostgreSQL suite passed **37/37** on disposable database `todir_sales_analysis_suite_20261204`, then the database was dropped. The cursor test committed a deterministic three-invoice multiline fixture, traversed all six line identities with page size 1, rejected a foreign-session cursor, and asserted uniqueness/completeness. F49 committed a finalized invoice from a second connection, proved it absent from the original `RepeatableRead` session, and proved it visible in a fresh session.
- No shared volume, shared business database, RLS policy or credential was deleted, reset or weakened. The earlier `todir_sales03r_20261203` acceptance template contains immutable `AN-CURSOR-*` residue from an earlier run and was not used as the exact-oracle source in this follow-up.

### Real Sales API/Worker/publication and browser proof

Disposable database `todir_sales_acceptance_real_20261204` was reconstructed through the normal Draft → lines → Finalized lifecycle from the canonical Sales fixture, with a committed comparison-period Sales invoice added to generate real analyzer recommendations. The fixture was removed with the disposable database after acceptance.

- Latest real Release API + AnalysisWorker run: `01a2407d-eee3-7b97-bd13-af50045bdfd7`, `Completed`.
- Independent financial reconciliation: `UnknownLegacyOrigin=1,000 EGP`, `NamedPos=700 EGP` (`800` sale less `100` completed return), `AnonymousPos=500 EGP`, `Sales=0 EGP` current-period contribution, total **2,200 EGP**. The named POS-origin invoice was excluded from the Invoicing source; no duplicate invoice, return credit note, failed checkout or refund revenue was added.
- Persisted publication: **7 evidence rows**, **5 analyzer-generated recommendations**, every recommendation had persisted evidence, **0 unresolved references**, and the hard evidence bound remained available. One real recommendation review was persisted as `Accepted` and re-read through the API.
- The run used a valid comparison-period fixture and explicit policy configuration; no recommendation row was manually inserted.
- Real frontend Playwright: `sales-intelligence-real-stack.spec.ts` **1/1 PASS** against local Vite → API → PostgreSQL → AnalysisWorker, with no mocked auth or financial response. It proved no implicit run, explicit submission, exact 2,200 EGP API result, channel reconciliation, evidence/recommendation linkage, real review persistence, Arabic RTL desktop, 390px Arabic mobile without horizontal overflow, and English LTR desktop. Inspected screenshots: `sales-real-initial-ar.png`, `sales-real-completed-ar.png`, `sales-real-mobile-ar.png`, `sales-real-desktop-en.png` under `artifacts/analysis-acceptance/sales-runtime-local-20261204-realstack/`.

The previously accepted Collections v3 oracle remains unchanged and is retained as the canonical regression: **622,815 EGP** gross open/due/overdue debit, **30,550 EGP** open credit, **592,265 EGP** signed net open/due, **39 evidence**, **35 recommendations**, **0 unresolved references**. No new Collections formula or expected value was introduced by this follow-up.

### Performance boundary and release status

This follow-up did not claim a new high-cardinality performance pass. Existing historical 1k–100k artifacts remain bounded local evidence only; the latest low-disk recovery attempt reached worker publication phases at 1k/10k/20k but did not serialize a complete calibrated matrix. Current free space was approximately 2.07 GB before disposable cleanup, and no Docker prune or database-volume deletion was performed. The supported production capacity remains unclaimed.

Status remains **NOT_COMPLETE** because the two unchanged external Subledger regressions, 17 owner-deferred F01–F50 rows, and complete fresh high-cardinality performance certification remain open. Production exposure, P4 and `MODULE COMPLETE` remain prohibited.

## Superseding local recovery execution — 2026-12-04

The earlier environment-blocked statements below are superseded by this local execution record. Docker Engine recovered non-destructively: the existing `todir-postgres-1` container was started from its existing named volume, completed WAL recovery, reported `healthy`, and `pg_isready` accepted connections on `127.0.0.1:15432`. No shared volume, business database, role, credential or RLS policy was deleted or reset.

Fresh `template0` database `todir_sales_local_20261204062547` completed the canonical DbMigrator and Development Seed: **315 ordered scripts**, `Development Seed Ready (version 2026-10-10)`, with separate admin (`postgres`) and runtime (`erp_app`) connections. F49 passed against that fresh migrated database, which was removed after acceptance. After the cursor assertion was made seed-safe, the rebuilt full Analysis suite passed **37/37** against the migrated local PostgreSQL fixture; the test treats an empty canonical seed population as valid while retaining uniqueness and foreign-cursor assertions when rows exist.

Real local API + separate AnalysisWorker + PostgreSQL runtime `sales-runtime-20261204063030_44ef5091` completed both scenarios:

- Sales run `01a23f51-af21-7cb5-ae50-38cb2061a498`: **2,200 EGP**, 6 persisted evidence rows, 0 recommendations, 0 unresolved references. Metrics included `sales_net_total=2,200 EGP`, `sales_gross_total=2,200 EGP`, `sales_returns=200 EGP`, and `sales_discount_total=0 EGP`.
- Collections v3 run `01a23f52-05ad-794b-96dc-80287f9ffd0e`: gross open/due/overdue debit **622,815 EGP**, open credit **30,550 EGP**, signed net open/due **592,265 EGP**, exactly **39 evidence**, **35 recommendations**, and **0 unresolved references**.
- Sales definition-scoped permission revocation returned **403** for history, create, result, evidence, recommendation, own-run and cancel boundaries; permissions were restored before the disposable database was removed. The worker logs recorded job claim, extraction, aggregation, selection, evidence and atomic publication completion.
- A follow-up review-boundary probe `sales-runtime-20261204064523_afb89991` inserted one persisted, evidence-linked review fixture into the disposable Sales result solely to exercise the otherwise-empty review endpoint. Revoking `analysis.sales-intelligence.recommendation.review` returned **403**; the restored-permission review request completed before disposal. Its synthetic review fixture is not used for the financial oracle; the exact 2,200 EGP oracle remains the `r4` run above.

Real frontend Playwright against the local Vite/API/Worker/PostgreSQL stack passed **3/3** for no implicit run, real Collections publication/review persistence/409 handling/English/390px Arabic mobile, and secondary-entity empty isolation. Fresh screenshots were inspected: Arabic desktop, English desktop, Arabic mobile, evidence drawer, review dialog, persisted outcomes and genuine empty result.

Performance execution was intentionally bounded by the recovered host’s low free disk (`~492 MB` after disposable cleanup). The local matrix reached real worker publication phases at **1k, 10k and 20k** mixed invoice/POS workloads, but the harness terminated before producing a complete report and no new performance pass is claimed. The retained historical 1k–100k artifact remains bounded evidence only; local operating-envelope and production-capacity claims remain deferred.

## Executed correction

- `analysis.sales_population_limit` is now classified as the existing localized dataset-limit business message in the Sales client. The focused frontend assertion passes.
- New comprehensive Sales requests now accept `DocumentDate` only. `PostingDate` fails closed at both the HTTP request boundary and analyzer boundary with `analysis.sales_date_basis_invalid`. Persisted historical results remain readable because this restriction is not applied to result retrieval.
- Definition-scoped Sales permissions are declared in the Analysis module manifest, enforced by the API for catalog, create, history, own-run, result, evidence, recommendation, review and cancellation resources, and guarded by the direct frontend route. Fresh API revocation/cursor proof is still environment-gated below.
- `docs/api/sales-openapi.json` now includes the existing order return-eligibility endpoint; the API contract gate reports 23 Sales paths and passes.

## Fresh executable results

| Check | Result |
|---|---|
| `CommercialSalesAnalyzerTests` | 16/16 PASS |
| F04 discount/tax/gross independent assertion | 1/1 PASS |
| F11 missing product identity assertion | 1/1 PASS |
| F49 repeatable-read finalization isolation | PASS; included in rebuilt 37/37 PostgreSQL Analysis suite |
| Invoicing module tests | 18/18 PASS |
| POS module tests | 32/32 PASS |
| Architecture tests | 23/23 PASS |
| Frontend tests | 319/319 PASS |
| Typecheck, frontend architecture/localization, API drift | PASS; API drift 64 paths |
| OpenAPI contract validation | PASS; Sales 23 paths |
| Release solution build | PASS; 0 warnings, 0 errors |
| Vite Release build | PASS |
| Format verification | PASS |

The rebuilt Analysis project was executed with separate runtime/admin connections: **37/37 passed**. The prior 23-pass/14-environment-gated result is historical and superseded.

## Runtime recovery evidence

The approved non-destructive recovery attempts were:

1. Docker Desktop and WSL process/service inspection.
2. `sc.exe start com.docker.service`, which returned `OpenService FAILED 5: Access is denied`.
3. `wsl --shutdown` followed by relaunching the existing Docker Desktop executable.

That earlier failure state is historical and superseded. The existing container was then started non-destructively, completed WAL recovery, became healthy, and Docker Engine/PostgreSQL were usable for the local acceptance runs. No credential bypass or reset was attempted.

The native PostgreSQL services on ports 5432/5433 were not substituted; the Docker PostgreSQL runtime/admin path was used. No shared volume, business data, RLS policy or database role was deleted, reset or weakened.

## Preserved accepted oracles

- Sales: **2,200 EGP**, six evidence rows, zero unresolved recommendation evidence references.
- Clean Development Seed Collections v3: gross open/due/overdue debit **622,815 EGP**, open credit **30,550 EGP**, signed net open/due **592,265 EGP**, exactly **39 evidence** and **35 recommendations**, zero unresolved references.
- The existing bounded Sales matrix retained 500 evidence rows and zero unresolved references per run. The calibrated 100k repetition remains unaccepted after local PostgreSQL became unresponsive; no production-capacity claim is made.
- The authoritative F01–F50 table contains **33 PASS/PASS FOR SOURCE CONTRACT rows** and **17 `DEFERRED_OWNER` rows**. The earlier prose claiming 18 deferred rows was stale and is corrected by this acceptance record; no undocumented nineteenth case is waived.

## Remaining blockers and classification

- `NON-BLOCKING — recovered environment`: Docker/PostgreSQL/API/AnalysisWorker/browser acceptance passed for the executed local scope; no administrative Docker repair was required after the existing container was restarted.
- `BLOCKER — performance evidence`: the fresh 1k/10k/20k attempt reached publication phases but did not produce a complete high-cardinality report after free disk fell to approximately 492MB. Historical bounded artifacts are not production capacity certification.
- `EXTERNAL BASELINE`: the two unchanged Subledger latency fixtures remain 2/2 failures (actual suggestions 0 versus expected 3/1); no Subledger source or test was changed.
- `OWNER DECISION REQUIRED`: the 17 deferred fixture rows and the already-recorded Finance/Product/Security/Service source-policy decisions remain governed separately. They are not silently implemented or waived here.

Production exposure, `MODULE COMPLETE`, and P4 authorization remain prohibited.
