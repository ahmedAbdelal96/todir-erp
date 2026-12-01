# Collections Pilot — P3 business acceptance evidence

**Phase gate:** `READY_FOR_FINANCE_OWNER_APPROVAL`  
**Engineering delivery status:** `COMPLETE`  
**Verification date:** 2026-12-02  
**Branch:** `dev`  
**Starting baseline:** `b7967afc1a7fd2c030b5e0d68021137344c02847`  
**Scope:** Collections Hygiene only; no P1 restart, Decision Recommendation module, P4, Quality changes, or production-capacity certification.

## Truth and ownership

| Fact | Owner | Verified implementation | Acceptance meaning |
|---|---|---|---|
| Party open item, polarity, due date, settlement and open amount | Subledger | `SubledgerCollectionsAnalysisSource` read capability | Analysis does not recalculate or write financial truth |
| Party display identity and legal-entity visibility | Directory | `ReadVisiblePartyDisplayNamesAsync` capability | Stable names are used only when visible under tenant/entity scope |
| Payment movement and bank reconciliation | Payments / Banking | No approved P3 analytical read capability was added | Cash collection is explicitly unsupported; no cash claim is emitted |
| Analysis result, evidence, recommendation and review state | Analysis | Definition v3, immutable publication, stable evidence identity, provenance columns and review API | Recommendations remain advisory and human-reviewed |

The closure correction also verifies that history/own-run access is not used as a fallback for result, evidence or recommendation resources. The frontend preserves legal-entity scope in these reads and clears a selected run on scope change. Internal source watermarks remain stored for provenance but are not shown as ordinary business copy; the page shows the localized publication time instead. Evidence and recommendation explanations are persisted with Arabic and English variants.

## Financial semantics proven

- Definition v3 reports gross open debit, gross due debit, gross overdue debit, open credit balance separately, signed net open position and signed net due position. A negative signed position is never presented as ordinary collectible debt.
- `open_credit_balance` is a positive open-credit amount, not cash received and not an automatic application.
- Extraction does not apply the reporting cutoff as a source filter; future-dated open items remain in the source result and are excluded only from due/overdue metrics.
- Recommendations are limited to debit overdue items at or above `1000` in source base currency, plus debit partial settlements. Each carries party, source reference, amount/currency, rule version, confidence, data-quality label and evidence reference.

The deterministic fixture in `CollectionsHygieneAnalyzerTests` verifies a future `EGP 5,000` debit plus an `EGP 1,000` credit: gross open debit `EGP 5,000`, open credit `EGP 1,000`, signed net open `EGP 4,000`, signed net due `EGP -1,000` at the earlier cutoff, stable party label, and no cash assertion. This is a formula fixture, not a production-capacity dataset.

The final correction evidence, including the RepeatableRead multi-page proof, real PostgreSQL mutation test, current benchmark repetitions and fresh screenshot inspection, is [collections-financial-consistency-correction.md](collections-financial-consistency-correction.md) with [machine-readable results](collections-financial-consistency-correction.json).

## Multi-page source consistency

The source capability now owns a bounded PostgreSQL `RepeatableRead`, read-only session for the whole extraction. The snapshot identity is captured before page one and reused across all `(due_date,id)` cursor pages; a 30-second lifetime, cancellation and rollback prevent an indefinitely held transaction. Directory identity reads occur after extraction in bounded batches and are recorded separately; no cross-module atomic snapshot is claimed. Stable evidence identity is `source_type|source_item_id`, so duplicate display references cannot attach a recommendation to the wrong source.

## Fresh disposable migration and seed

- Database: `todir_p3_final_corrections_20261129` on the local PostgreSQL 18.6 Docker service, port `15432`.
- Command: `dotnet run --no-build --project backend/DbMigrator/DbMigrator.csproj -c Release -- --seed development`.
- Result: `289` ordered scripts from `28` module manifests; Development Seed Ready `2026-10-10`; Atlas and Delta each seeded with `71` Subledger open items.
- No `-PreMigrationSql` compatibility workaround was used. The database was newly created and was not a shared/customer database.

## Verification commands and outcomes

| Gate | Command / evidence | Result |
|---|---|---|
| Backend build | `dotnet build backend/Backend.sln --no-restore -c Release -p:DisableApiPortCleanup=true` | PASS, 0 warnings / 0 errors |
| Analysis functional + PostgreSQL reliability | `dotnet test backend/Tests/Modules/Analysis/AnalysisTests.csproj -c Release --filter 'FullyQualifiedName~CollectionsHygieneAnalyzerTests|FullyQualifiedName~AnalysisPostgresIntegrationTests'` against disposable DB | PASS, 10/10 |
| Directory owner capability | `dotnet test backend/Tests/Modules/Directory/DirectoryTests.csproj --no-restore -c Release` | PASS, 11/11 |
| Subledger authorization + snapshot consistency | `dotnet test backend/Tests/Modules/Subledger/SubledgerTests.csproj -c Release --filter 'FullyQualifiedName~SubledgerAuthorizationTests|FullyQualifiedName~SubledgerCollectionsAnalysisConsistencyTests'` | PASS, 3/3 authorization plus 1/1 real PostgreSQL snapshot test |
| Runtime tenant/security boundary | `dotnet test backend/Tests/Security/SecurityTests.csproj --no-restore -c Release` against disposable DB | PASS, 7/7 |
| Frontend type/language/API/architecture | `pnpm run typecheck`; `pnpm run localization:verify`; `pnpm run api:drift`; `pnpm run architecture:frontend` | PASS |
| Closure correction focused verification | `dotnet build backend/Modules/Analysis/Analysis.csproj -c Release --no-restore`; focused analyzer tests; `pnpm --dir frontend exec tsc --noEmit --project tsconfig.json`; `git diff --check` | PASS: Analysis build 0 warnings/0 errors; analyzer tests 4/4; frontend typecheck and diff check PASS |
| Hardened diagnostic workload | `platform-performance-benchmark.ps1 -Mode diagnostic ... -ArtifactDirectory artifacts/performance/p3-final-corrections-diagnostic` | PASS; 210/210 requests, zero errors; p95/p99 correctly `INSUFFICIENT_SAMPLES` |
| Hardened controlled workload A | `platform-performance-benchmark.ps1 -Mode load -RequestsPerEndpoint 100 -Concurrency 1,4,8 ...` | PASS; 6,600/6,600, zero errors, zero maximum lock waits; p50/p95/p99 measured |
| Hardened controlled workload B | same command with a fresh generated disposable database | PASS; 6,600/6,600, zero errors, zero maximum lock waits; p50/p95/p99 measured |

## Controlled-load measurements

Latency is milliseconds. These are local observations, not SLOs or production capacity limits. The full rows and raw samples are in the final correction evidence and ignored artifact directories.

| Repetition / scenario | p50 | p95 | p99 | throughput RPS |
|---|---:|---:|---:|---:|
| load A all measured rows | 18.82–1992.76 | 22.71–2276.18 | 26.97–2337.32 | 0.50–133.14 |
| load B all measured rows | 20.51–1995.62 | 25.50–2079.45 | 29.10–2158.19 | 0.50–110.87 |

Resource observations across the successful repetitions: PostgreSQL sampled connections `17–26`, active sessions `1–2`, lock waits `0`; API peak working set approximately `287–309 MiB`, Worker `94–184 MiB`; Docker PostgreSQL peak CPU was approximately `529%` in the captured samples. The host is shared, so these are contention signals, not product limits. Scenario C/D/E overlap and worker recovery completed in both repetitions.

## P3 gate review

| Gate | Status | Evidence / limitation |
|---|---|---|
| Functional truth and polarity | PASS | Definition v3 fixture and Analysis 10/10; gross debit, separate credit and signed positions are explicit |
| Source completeness | PASS_WITH_LIMITS | Current open items are extracted without due truncation; historical knowledge-time and branch scope remain unsupported |
| Temporal correctness | PASS_WITH_LIMITS | `due`/`overdue` cutoff is deterministic; source is current-only and disclosed |
| Cash/noncash separation | PASS_WITH_LIMITS | Credits are noncash evidence; cash metrics are not claimed without Payments/Banking owner capability |
| Provenance and reproducibility | PASS | Stable party/source/rule metadata persisted; snapshot watermark, Directory read time and warnings published |
| Tenant/entity isolation | PASS | RLS/security tests 7/7 and owner capabilities use tenant/entity visibility |
| UX/product journey | PASS_WITH_OWNER_REVIEW | RTL/LTR, explicit run, warnings, evidence, recommendation review and reject action are implemented; finance owner approval remains |
| Operational performance | PASS_WITH_LOCAL_LIMITS | Diagnostic plus two hardened controlled repetitions; 100 samples/row, concurrency 1/4/8, Development Seed dataset only |
| Documentation/checksum continuity | PASS | This record, JSON manifest and enterprise-analysis index are synchronized before delivery |

## Remaining owner decisions and limits

1. Finance/domain owner must approve the signed display semantics and the explicit deferral of cash KPIs; engineering completion does not represent that approval.
2. A future authorized scope may add historical/as-of and branch-capable owner contracts; this mission does not invent them.
3. Production capacity, customer-scale distribution, multi-tenant contention, broker contention and autoscaling remain unverified.
4. The two known large-scale Subledger fixture assertions remain outside Analysis ownership and were not changed.
