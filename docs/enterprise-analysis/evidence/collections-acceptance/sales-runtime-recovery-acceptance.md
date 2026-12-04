# P5-SALES — Runtime Recovery and Final Acceptance Evidence

Date: 2026-12-04  
Baseline: `d6f496946902918cd75b5c22a15be84c34f38319`  
Status: `NOT_COMPLETE`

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
| F49 repeatable-read finalization isolation | NOT EXECUTED: missing migrated PostgreSQL connection |
| Invoicing module tests | 18/18 PASS |
| POS module tests | 32/32 PASS |
| Architecture tests | 23/23 PASS |
| Frontend tests | 319/319 PASS |
| Typecheck, frontend architecture/localization, API drift | PASS; API drift 64 paths |
| OpenAPI contract validation | PASS; Sales 23 paths |
| Release solution build | PASS; 0 warnings, 0 errors |
| Vite Release build | PASS |
| Format verification | PASS |

The full Analysis project was executed after the last source change: 23 tests passed and 14 PostgreSQL environment-gated tests failed at their explicit connection guard because `TODIR_ANALYSIS_TEST_CONNECTION` and `TODIR_ANALYSIS_ADMIN_CONNECTION` are unavailable. These are not waivers or converted passes.

## Runtime recovery evidence

The approved non-destructive recovery attempts were:

1. Docker Desktop and WSL process/service inspection.
2. `sc.exe start com.docker.service`, which returned `OpenService FAILED 5: Access is denied`.
3. `wsl --shutdown` followed by relaunching the existing Docker Desktop executable.

After recovery, `com.docker.service` remained `Stopped`, the `docker-desktop` WSL distribution remained stopped, and Docker Desktop logs continued to report `connect tcp 192.168.65.7:2376: no route to host`. Docker Engine `/version`, `/containers/json` and `docker compose ps` could not provide a usable engine. Port `127.0.0.1:15432` is owned by `com.docker.backend`, but it was not accepted as PostgreSQL evidence and no credential bypass or reset was attempted.

The native PostgreSQL services on ports 5432/5433 are not used: the approved disposable runtime/admin credentials were not available and password authentication was rejected. No shared volume, business data, RLS policy or database role was deleted, reset or weakened.

## Preserved accepted oracles

- Sales: **2,200 EGP**, six evidence rows, zero unresolved recommendation evidence references.
- Clean Development Seed Collections v3: gross open/due/overdue debit **622,815 EGP**, open credit **30,550 EGP**, signed net open/due **592,265 EGP**, exactly **39 evidence** and **35 recommendations**, zero unresolved references.
- The existing bounded Sales matrix retained 500 evidence rows and zero unresolved references per run. The calibrated 100k repetition remains unaccepted after local PostgreSQL became unresponsive; no production-capacity claim is made.
- The authoritative F01–F50 table contains **33 PASS/PASS FOR SOURCE CONTRACT rows** and **17 `DEFERRED_OWNER` rows**. The earlier prose claiming 18 deferred rows was stale and is corrected by this acceptance record; no undocumented nineteenth case is waived.

## Remaining blockers and classification

- `BLOCKER — environment`: healthy disposable PostgreSQL/API/AnalysisWorker and authenticated browser acceptance cannot be rerun until Docker Engine/WSL networking is repaired or a governed isolated CI acceptance job is available. The precise local administrative operation is to restore/start Docker Desktop Service and repair the WSL/Hyper-V engine route; no destructive reset is authorized.
- `BLOCKER — acceptance evidence`: F49, current history/cursor/revocation probes, fresh Sales/Collections publication after the current change, and the real browser RTL/LTR/mobile journey remain unverified in this environment.
- `EXTERNAL BASELINE`: the two unchanged Subledger latency fixtures remain 2/2 failures (actual suggestions 0 versus expected 3/1); no Subledger source or test was changed.
- `OWNER DECISION REQUIRED`: the 17 deferred fixture rows and the already-recorded Finance/Product/Security/Service source-policy decisions remain governed separately. They are not silently implemented or waived here.

Production exposure, `MODULE COMPLETE`, and P4 authorization remain prohibited.
