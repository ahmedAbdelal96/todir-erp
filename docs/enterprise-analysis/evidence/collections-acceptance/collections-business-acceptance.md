# Collections Pilot — P3 business acceptance evidence

**Phase gate:** `P3_READY_FOR_OWNER_APPROVAL`  
**Engineering delivery status:** `COMPLETE`  
**Verification date:** 2026-11-29  
**Branch:** `dev`  
**Starting baseline:** `5905524a906b16a2195e761e40fa79e8609b1f76`  
**Scope:** Collections Hygiene only; no P1 restart, Decision Recommendation module, P4, Quality changes, or production-capacity certification.

## Truth and ownership

| Fact | Owner | Verified implementation | Acceptance meaning |
|---|---|---|---|
| Party open item, polarity, due date, settlement and open amount | Subledger | `SubledgerCollectionsAnalysisSource` read capability | Analysis does not recalculate or write financial truth |
| Party display identity and legal-entity visibility | Directory | `ReadVisiblePartyDisplayNamesAsync` capability | Stable names are used only when visible under tenant/entity scope |
| Payment movement and bank reconciliation | Payments / Banking | No approved P3 analytical read capability was added | Cash collection is explicitly unsupported; no cash claim is emitted |
| Analysis result, evidence, recommendation and review state | Analysis | Definition v2, immutable publication, provenance columns and review API | Recommendations remain advisory and human-reviewed |

## Financial semantics proven

- `open_balance` = signed sum of current open receivable `open_base_carrying_amount`; `Debit` is positive and `Credit` is negative.
- `due_balance` = the same signed sum where `due_date <= cutoff`.
- `overdue_balance` = the same signed sum where `due_date < cutoff`.
- `available_credit` = positive sum of open `Credit` amounts, shown separately so a credit never inflates receivables or masquerades as cash.
- Extraction does not apply the reporting cutoff as a source filter; future-dated open items remain in the source result and are excluded only from due/overdue metrics.
- Recommendations are limited to debit overdue items at or above `1000` in source base currency, plus debit partial settlements. Each carries party, source reference, amount/currency, rule version, confidence, data-quality label and evidence reference.

The deterministic fixture in `CollectionsHygieneAnalyzerTests` verifies a future `EGP 5,000` debit plus an `EGP 1,000` credit: net open `EGP 4,000`, due at the earlier cutoff `EGP -1,000`, available credit `EGP 1,000`, stable party label, and no cash assertion. This is a formula fixture, not a production-capacity dataset.

## Fresh disposable migration and seed

- Database: `todir_p3_collections_acceptance_20261129` on the local PostgreSQL 18 Docker service, port `15432`.
- Command: `dotnet run --no-build --project backend/DbMigrator/DbMigrator.csproj -c Release -- --seed development`.
- Result: `289` ordered scripts from `28` module manifests; Development Seed Ready `2026-10-10`; Atlas and Delta each seeded with `71` Subledger open items.
- No `-PreMigrationSql` compatibility workaround was used. The database was newly created and was not a shared/customer database.

## Verification commands and outcomes

| Gate | Command / evidence | Result |
|---|---|---|
| Backend build | `dotnet build backend/Backend.sln --no-restore -c Release -p:DisableApiPortCleanup=true` | PASS, 0 warnings / 0 errors |
| Analysis functional + PostgreSQL reliability | `dotnet test backend/Tests/Modules/Analysis/AnalysisTests.csproj --no-restore -c Release` against disposable DB | PASS, 9/9 |
| Directory owner capability | `dotnet test backend/Tests/Modules/Directory/DirectoryTests.csproj --no-restore -c Release` | PASS, 11/11 |
| Subledger authorization compatibility | `dotnet test backend/Tests/Modules/Subledger/SubledgerTests.csproj --no-restore -c Release --filter FullyQualifiedName~SubledgerAuthorizationTests` | PASS, 3/3 |
| Runtime tenant/security boundary | `dotnet test backend/Tests/Security/SecurityTests.csproj --no-restore -c Release` against disposable DB | PASS, 7/7 |
| Frontend type/language/API/architecture | `pnpm run typecheck`; `pnpm run localization:verify`; `pnpm run api:drift`; `pnpm run architecture:frontend` | PASS |
| Diagnostic workload | `analysis-mixed-load-benchmark.ps1 -OperationalRequests 10 -WarmupRequests 4 -OperationalConcurrency 4 -AnalysisConcurrency 4 -SyntheticOpenItems 20000` | PASS; 5 scenarios, 50/50 requests, zero errors; p95/p99 correctly `INSUFFICIENT_SAMPLES` |
| Controlled workload repetition 1 | 240 requests/scenario, warm-up 24, concurrency 8, Analysis concurrency 4, order `c,a,e,b,d` | PASS; 1,200/1,200, zero errors, zero lock waits; p50/p95/p99 measured |
| Controlled workload repetition 2 | 240 requests/scenario, warm-up 24, concurrency 8, Analysis concurrency 4, order `d,b,a,e,c` | PASS; 1,200/1,200, zero errors, zero lock waits; p50/p95/p99 measured |

## Controlled-load measurements

Latency is milliseconds. These are local observations, not SLOs or production capacity limits.

| Repetition / scenario | p50 | p95 | p99 | throughput RPS |
|---|---:|---:|---:|---:|
| 1 / A | 232.80 | 371.52 | 428.65 | 33.76 |
| 1 / B | 310.90 | 466.10 | 519.76 | 24.87 |
| 1 / C | 248.48 | 363.93 | 388.74 | 30.39 |
| 1 / D | 390.26 | 648.92 | 682.54 | 19.43 |
| 1 / E | 285.16 | 435.62 | 462.31 | 26.56 |
| 2 / A | 351.84 | 543.72 | 596.44 | 21.31 |
| 2 / B | 349.00 | 630.72 | 700.49 | 21.30 |
| 2 / C | 543.35 | 746.50 | 809.69 | 14.57 |
| 2 / D | 320.99 | 597.72 | 671.77 | 23.14 |
| 2 / E | 387.98 | 548.04 | 609.26 | 20.11 |

Resource observations across the successful repetitions: PostgreSQL sampled connections `17–26`, active sessions `1–2`, lock waits `0`; API peak working set approximately `287–309 MiB`, Worker `94–184 MiB`; Docker PostgreSQL peak CPU was approximately `529%` in the captured samples. The host is shared, so these are contention signals, not product limits. Scenario C/D/E overlap and worker recovery completed in both repetitions.

## P3 gate review

| Gate | Status | Evidence / limitation |
|---|---|---|
| Functional truth and polarity | PASS | Unit fixture and Analysis 9/9; debit/credit semantics are explicit |
| Source completeness | PASS_WITH_LIMITS | Current open items are extracted without due truncation; historical knowledge-time and branch scope remain unsupported |
| Temporal correctness | PASS_WITH_LIMITS | `due`/`overdue` cutoff is deterministic; source is current-only and disclosed |
| Cash/noncash separation | PASS_WITH_LIMITS | Credits are noncash evidence; cash metrics are not claimed without Payments/Banking owner capability |
| Provenance and reproducibility | PASS | Stable party/source/rule metadata persisted; source watermark and warnings published |
| Tenant/entity isolation | PASS | RLS/security tests 7/7 and owner capabilities use tenant/entity visibility |
| UX/product journey | PASS_WITH_OWNER_REVIEW | RTL/LTR, explicit run, warnings, evidence, recommendation review and reject action are implemented; finance owner approval remains |
| Operational performance | PASS_WITH_LOCAL_LIMITS | Two reordered controlled repetitions; Development Seed + 20,000 synthetic items only |
| Documentation/checksum continuity | PASS | This record, JSON manifest and enterprise-analysis index are synchronized before delivery |

## Remaining owner decisions and limits

1. Finance/domain owner must approve the signed display semantics and the explicit deferral of cash KPIs.
2. A future authorized scope may add historical/as-of and branch-capable owner contracts; this mission does not invent them.
3. Production capacity, customer-scale distribution, multi-tenant contention, broker contention and autoscaling remain unverified.
4. The two known large-scale Subledger fixture assertions remain outside Analysis ownership and were not changed.
